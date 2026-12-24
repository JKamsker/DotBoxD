using DotBoxD.Codecs.MessagePack;
using DotBoxD.Services.Buffers;
using DotBoxD.Services.Peer;
using DotBoxD.Services.Server;
using DotBoxD.Services.Transport;
using Xunit;

namespace DotBoxD.Services.Tests.Host;

public sealed class RpcHostPeerOptionsFactoryCancellationTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task StopAsync_AfterOptionsFactoryCancellation_DoesNotConfigureRejectedPeer()
    {
        var channel = new RecordingChannel();
        var transport = new OneConnectionServerTransport(channel);
        var factoryEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var factoryToken = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFactory = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var configureCalls = 0;

        await using var host = RpcHost
            .Listen(transport, new MessagePackRpcSerializer(), null, async (_, ct) =>
            {
                factoryToken.TrySetResult(ct);
                factoryEntered.TrySetResult();
                await releaseFactory.Task.ConfigureAwait(false);
                return new RpcPeerOptions();
            })
            .ForEachPeer(_ => Interlocked.Increment(ref configureCalls));

        try
        {
            await host.StartAsync().WaitAsync(Timeout);
            await factoryEntered.Task.WaitAsync(Timeout);

            var stop = host.StopAsync();
            var token = await factoryToken.Task.WaitAsync(Timeout);
            await WaitForAsync(() => token.IsCancellationRequested);

            releaseFactory.TrySetResult();
            await stop.WaitAsync(Timeout);

            Assert.True(token.IsCancellationRequested);
            Assert.False(channel.IsConnected);
            Assert.Equal(0, Volatile.Read(ref configureCalls));
        }
        finally
        {
            releaseFactory.TrySetResult();
        }
    }

    private static async Task WaitForAsync(Func<bool> predicate)
    {
        using var cts = new CancellationTokenSource(Timeout);
        while (!predicate())
        {
            await Task.Delay(10, cts.Token);
        }
    }

    private sealed class OneConnectionServerTransport(IRpcChannel connection) : IServerTransport
    {
        private int _accepted;

        public Task StartAsync(CancellationToken ct = default) => Task.CompletedTask;

        public async Task<IRpcChannel> AcceptAsync(CancellationToken ct = default)
        {
            if (Interlocked.Exchange(ref _accepted, 1) == 0)
            {
                return connection;
            }

            await Task.Delay(System.Threading.Timeout.InfiniteTimeSpan, ct).ConfigureAwait(false);
            throw new InvalidOperationException("The cancelled accept should not resume.");
        }

        public Task StopAsync(CancellationToken ct = default) => Task.CompletedTask;

        public ValueTask DisposeAsync() => default;
    }

    private sealed class RecordingChannel : IRpcChannel
    {
        private int _disposed;

        public bool IsConnected => Volatile.Read(ref _disposed) == 0;

        public string RemoteEndpoint => "options-factory://test";

        public Task SendAsync(ReadOnlyMemory<byte> data, CancellationToken ct = default) => Task.CompletedTask;

        public Task<Payload> ReceiveAsync(CancellationToken ct = default) =>
            Task.FromException<Payload>(new InvalidOperationException("The rejected peer must not start."));

        public ValueTask DisposeAsync()
        {
            Interlocked.Exchange(ref _disposed, 1);
            return default;
        }
    }
}
