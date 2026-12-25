using DotBoxD.Codecs.MessagePack;
using DotBoxD.Services.Server;
using DotBoxD.Services.Transport;
using Xunit;

namespace DotBoxD.Services.Tests.Host;

/// <summary>
/// Once the start token is cancelled, every await in a stop can complete synchronously. The host must
/// still publish and clear that stop correctly so it can be stopped again or restarted.
/// </summary>
public sealed class RpcHostRestartAfterCancellationTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task StartAsync_AfterStartTokenCanceledAndHostStopped_AcceptsAgain()
    {
        var transport = new SynchronousStopTransport();
        await using var host = RpcHost.Listen(transport, new MessagePackRpcSerializer());
        await StartThenCancelAsync(host, transport);
        await host.StopAsync().WaitAsync(Timeout);

        await host.StartAsync().WaitAsync(Timeout);

        await transport.WaitForAcceptAsync();
        await host.StopAsync().WaitAsync(Timeout);
        Assert.Equal(2, transport.StopCalls);
    }

    [Fact]
    public async Task StopAsync_AfterSynchronousStopFailure_RetriesListenerStop()
    {
        var transport = new SynchronousStopTransport();
        await using var host = RpcHost.Listen(transport, new MessagePackRpcSerializer());
        await StartThenCancelAsync(host, transport);
        transport.OnStop = static () => throw new InvalidOperationException("stop sentinel");
        await Assert.ThrowsAsync<InvalidOperationException>(() => host.StopAsync().WaitAsync(Timeout));

        transport.OnStop = null;
        await host.StopAsync().WaitAsync(Timeout);

        Assert.Equal(2, transport.StopCalls);
    }

    [Fact]
    public async Task StopAsync_AfterStartTokenCanceled_DoesNotHoldLifecycleLockDuringListenerStop()
    {
        var transport = new SynchronousStopTransport();
        await using var host = RpcHost.Listen(transport, new MessagePackRpcSerializer());
        await StartThenCancelAsync(host, transport);
        var enteredLock = false;

        // ForEachPeer takes the lifecycle lock, so another thread can only finish it if stop released the lock.
        transport.OnStop = () => enteredLock = Task.Run(() => host.ForEachPeer(static _ => { })).Wait(Timeout);
        await host.StopAsync().WaitAsync(Timeout * 2);

        Assert.True(enteredLock);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task StopAsync_WhenListenerStopJoinsHostStop_Completes(bool cancelStartToken)
    {
        var transport = new SynchronousStopTransport();
        var host = RpcHost.Listen(transport, new MessagePackRpcSerializer());
        if (cancelStartToken)
        {
            await StartThenCancelAsync(host, transport);
        }
        else
        {
            await host.StartAsync();
            await transport.WaitForAcceptAsync();
        }

        transport.OnStop = () => host.StopAsync().GetAwaiter().GetResult();
        await Task.Run(() => host.StopAsync()).WaitAsync(Timeout);

        Assert.Equal(1, transport.StopCalls);
        await host.DisposeAsync().AsTask().WaitAsync(Timeout);
    }

    private static async Task StartThenCancelAsync(RpcHost host, SynchronousStopTransport transport)
    {
        using var cts = new CancellationTokenSource();
        await host.StartAsync(cts.Token).WaitAsync(Timeout);
        await transport.WaitForAcceptAsync();

        // Without xUnit's synchronization context the accept loop ends inline, before Cancel returns.
        await Task.Run(cts.Cancel);
    }

    private sealed class SynchronousStopTransport : IServerTransport
    {
        private readonly SemaphoreSlim _accepts = new(0);
        private int _stopCalls;

        public Action? OnStop { get; set; }

        public int StopCalls => Volatile.Read(ref _stopCalls);

        public async Task WaitForAcceptAsync() => Assert.True(await _accepts.WaitAsync(Timeout));

        public Task StartAsync(CancellationToken ct = default) => Task.CompletedTask;

        public Task<IRpcChannel> AcceptAsync(CancellationToken ct = default)
        {
            // Deliberately without RunContinuationsAsynchronously, so cancellation ends the accept loop inline.
            var accept = new TaskCompletionSource<IRpcChannel>();
            ct.Register(() => accept.TrySetCanceled(ct));
            _accepts.Release();
            return accept.Task;
        }

        public Task StopAsync(CancellationToken ct = default)
        {
            Interlocked.Increment(ref _stopCalls);
            OnStop?.Invoke();
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => default;
    }
}
