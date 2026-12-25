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
        await StopWithoutContextAsync(host);

        await host.StartAsync().WaitAsync(Timeout);

        await transport.WaitForAcceptAsync();
        await StopWithoutContextAsync(host);
        Assert.Equal(2, transport.StopCalls);
    }

    [Fact]
    public async Task StopAsync_AfterSynchronousStopFailure_RetriesListenerStop()
    {
        var transport = new SynchronousStopTransport();
        await using var host = RpcHost.Listen(transport, new MessagePackRpcSerializer());
        await StartThenCancelAsync(host, transport);
        transport.OnStop = static () => throw new InvalidOperationException("stop sentinel");
        await Assert.ThrowsAsync<InvalidOperationException>(() => StopWithoutContextAsync(host));

        transport.OnStop = null;
        await StopWithoutContextAsync(host);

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
        await StopWithoutContextAsync(host);

        Assert.True(enteredLock);
    }

    [Fact]
    public async Task StopAsync_WhenStartTokenCallbackJoinsStop_Completes()
    {
        // The stop must resume on another thread: disposing the token source on the callback's own thread never waits.
        var transport = new SynchronousStopTransport { StopResult = static () => Task.Delay(20) };
        var host = RpcHost.Listen(transport, new MessagePackRpcSerializer());
        transport.OnLifetimeCanceled = () => host.StopAsync().GetAwaiter().GetResult();

        // Cancelling runs the callback while this thread is still inside the start token's Cancel.
        await StartThenCancelAsync(host, transport).WaitAsync(Timeout);

        Assert.Equal(1, transport.StopCalls);
        await host.DisposeAsync().AsTask().WaitAsync(Timeout);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task StartAsync_WhenStartTokenCallbackJoinsStart_Completes(bool listenerStartFails)
    {
        var listenerStart = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var callbackEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var transport = new SynchronousStopTransport { StartResult = listenerStart.Task };
        var host = RpcHost.Listen(transport, new MessagePackRpcSerializer());
        using var cts = new CancellationTokenSource();
        var start = host.StartAsync(cts.Token);
        transport.OnLifetimeCanceled = () =>
        {
            callbackEntered.SetResult();
            ((IAsyncResult)start).AsyncWaitHandle.WaitOne();
        };

        var cancel = Task.Run(cts.Cancel);
        await callbackEntered.Task.WaitAsync(Timeout);
        if (listenerStartFails)
        {
            listenerStart.SetException(new InvalidOperationException("start sentinel"));
        }
        else
        {
            listenerStart.SetResult();
        }

        await Assert.ThrowsAsync<InvalidOperationException>(() => start.WaitAsync(Timeout));
        await cancel.WaitAsync(Timeout);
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

    // xUnit's synchronization context would queue the stop instead of letting it complete inline.
    private static Task StopWithoutContextAsync(RpcHost host) =>
        Task.Run(() => host.StopAsync()).WaitAsync(Timeout * 2);

    private sealed class SynchronousStopTransport : IServerTransport
    {
        private readonly SemaphoreSlim _accepts = new(0);
        private int _stopCalls;

        public Action? OnStop { get; set; }

        public Action? OnLifetimeCanceled { get; set; }

        public Task StartResult { get; init; } = Task.CompletedTask;

        public Func<Task> StopResult { get; set; } = static () => Task.CompletedTask;

        public int StopCalls => Volatile.Read(ref _stopCalls);

        public async Task WaitForAcceptAsync() => Assert.True(await _accepts.WaitAsync(Timeout));

        public Task StartAsync(CancellationToken ct = default)
        {
            ct.Register(() => OnLifetimeCanceled?.Invoke());
            return StartResult;
        }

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
            return StopResult();
        }

        public ValueTask DisposeAsync() => default;
    }
}
