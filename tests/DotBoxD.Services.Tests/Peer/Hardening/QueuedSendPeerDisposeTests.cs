using DotBoxD.Codecs.MessagePack;
using DotBoxD.Services.Buffers;
using DotBoxD.Services.Exceptions;
using DotBoxD.Services.Peer;
using DotBoxD.Services.Transport;
using Xunit;

namespace DotBoxD.Services.Tests.Peer.Hardening;

/// <summary>Calls waiting for another call's write on a channel without its own write queue.</summary>
public sealed class QueuedSendPeerDisposeTests
{
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(10);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Dispose_fails_every_call_waiting_to_send(bool frames)
    {
        // Which calls still wait when the peer finishes stopping is a race, so several peers are tried.
        for (var attempt = 0; attempt < 20; attempt++)
        {
            await DisposeWithWaitingCallsAsync(frames);
        }
    }

    private static async Task DisposeWithWaitingCallsAsync(bool frames)
    {
        var channel = frames ? new StalledFrameChannel() : new StalledChannel();
        var peer = RpcPeer.Over(channel, new MessagePackRpcSerializer(), new RpcPeerOptions
        {
            RequestTimeout = Timeout.InfiniteTimeSpan
        }).Start();
        var calls = Enumerable.Range(0, 50).Select(_ => peer.InvokeAsync("Remote", "Run")).ToArray();
        await channel.WriteStalled.Task.WaitAsync(TestTimeout);

        await peer.DisposeAsync().AsTask().WaitAsync(TestTimeout);

        foreach (var call in calls)
        {
            await Assert.ThrowsAsync<ServiceConnectionException>(() => call.WaitAsync(TestTimeout));
        }
    }

    private class StalledChannel : IRpcChannel
    {
        private readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource WriteStalled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool IsConnected => !_closed.Task.IsCompleted;

        public string RemoteEndpoint => "stalled";

        public async Task SendAsync(ReadOnlyMemory<byte> data, CancellationToken ct = default)
        {
            WriteStalled.TrySetResult();
            await _closed.Task.WaitAsync(ct);
            throw new ServiceConnectionException("Channel closed.");
        }

        public async Task<Payload> ReceiveAsync(CancellationToken ct = default)
        {
            await _closed.Task.WaitAsync(ct);
            return Payload.Empty;
        }

        public ValueTask DisposeAsync()
        {
            _closed.TrySetResult();
            return default;
        }
    }

    private sealed class StalledFrameChannel : StalledChannel, IRpcFrameChannel
    {
        public async ValueTask SendFrameValueAsync(PooledBufferWriter frame, CancellationToken ct = default)
        {
            using (frame)
            {
                await SendAsync(frame.WrittenMemory, ct);
            }
        }

        public ValueTask SendValueAsync(ReadOnlyMemory<byte> data, CancellationToken ct = default) =>
            new(SendAsync(data, ct));

        public ValueTask<Payload> ReceiveValueAsync(CancellationToken ct = default) => new(ReceiveAsync(ct));

        public async ValueTask<RpcFrame> ReceiveFrameValueAsync(CancellationToken ct = default)
        {
            _ = await ReceiveAsync(ct);
            return default;
        }
    }
}
