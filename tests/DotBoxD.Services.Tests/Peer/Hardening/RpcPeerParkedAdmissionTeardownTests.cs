using System.Buffers;
using DotBoxD.Codecs.MessagePack;
using DotBoxD.Services.Buffers;
using DotBoxD.Services.Exceptions;
using DotBoxD.Services.Peer;
using DotBoxD.Services.Protocol;
using DotBoxD.Services.Serialization;
using DotBoxD.Services.Server;
using DotBoxD.Services.Transport;
using Xunit;

namespace DotBoxD.Services.Tests.Peer.Hardening;

/// <summary>
/// A read loop parked waiting for inbound byte budget must leave that wait when the peer is torn down. A remote that
/// stopped reading is dropped without cancelling the read loop's token, so the wait used to last until the handlers
/// holding the budget finished, which for a handler that ignores cancellation is never.
/// </summary>
public sealed class RpcPeerParkedAdmissionTeardownTests
{
    private static readonly TimeSpan Timeout5s = TimeSpan.FromSeconds(5);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Dropping_a_stalled_remote_ends_a_read_loop_parked_on_a_full_inbound_queue(bool byteBudget)
    {
        var serializer = new MessagePackRpcSerializer();
        await using var connection = new StalledWriteConnection();
        var dispatcher = new StuckDispatcher();
        // Byte budget: frame 1 holds the 1-byte budget and frame 2 parks waiting for bytes. Queue slot: frame 1 runs,
        // frame 2 fills the one-slot queue and frame 3 parks waiting for a slot.
        var frames = Enumerable.Range(1, byteBudget ? 2 : 3).Select(id => Request(serializer, id)).ToArray();
        var parked = frames[^1];
        foreach (var frame in frames)
        {
            connection.Enqueue(frame);
        }

        var disconnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var peer = RpcPeer
            .Over(
                connection,
                serializer,
                new RpcPeerOptions
                {
                    InboundQueueCapacity = byteBudget ? 100 : 1,
                    MaxInboundBytes = byteBudget ? 1 : null,
                    MaxConcurrentInboundDispatch = 1,
                    QueueFullMode = QueueFullMode.Wait,
                    MaxPendingOutboundFrames = 1,
                    InboundDrainTimeout = TimeSpan.FromMilliseconds(100),
                    RequestTimeout = Timeout.InfiniteTimeSpan,
                })
            .Provide((IServiceDispatcher)dispatcher);
        peer.Disconnected += (_, _) => disconnected.TrySetResult();
        peer.Start();

        try
        {
            // Frame 1 is held by a handler that ignores cancellation; the last frame parks the read loop.
            await dispatcher.Entered.WaitAsync(Timeout5s);
            await WaitUntilAsync(() => connection.ReceiveCount == frames.Length);

            // The remote does not read: one call's write parks, the next exceeds the backlog and drops the connection.
            var stuckCall = peer.InvokeAsync<int>("Remote", "Call");
            await WaitUntilAsync(() => connection.WritesStarted == 1);
            await Assert.ThrowsAsync<ServiceConnectionException>(() => peer.InvokeAsync<int>("Remote", "Call"));
            await disconnected.Task.WaitAsync(Timeout5s);
            await Assert.ThrowsAnyAsync<Exception>(() => stuckCall.WaitAsync(Timeout5s));

            // The read loop left the wait and released the frame it held, although the handler is still running.
            await WaitUntilAsync(() => IsDisposed(parked));
            Assert.False(dispatcher.Released);
        }
        finally
        {
            dispatcher.Release();
        }
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + Timeout5s;
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("The condition was not met in time.");
            }

            await Task.Delay(10);
        }
    }

    private static Payload Request(ISerializer serializer, int messageId) =>
        MessageFramer.FrameMessage(
            serializer,
            messageId,
            MessageType.Request,
            new RpcRequest { MessageId = messageId, ServiceName = StuckDispatcher.Service, MethodName = "Hold" },
            ReadOnlySpan<byte>.Empty);

    private static bool IsDisposed(Payload frame)
    {
        try
        {
            _ = frame.Memory;
            return false;
        }
        catch (ObjectDisposedException)
        {
            return true;
        }
    }

    private sealed class StuckDispatcher : IServiceDispatcher
    {
        public const string Service = "Stuck";

        private readonly TaskCompletionSource _entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public string ServiceName => Service;

        public Task Entered => _entered.Task;

        public bool Released => _release.Task.IsCompleted;

        // Ignores its cancellation token on purpose: only the test releases it.
        public async Task DispatchAsync(
            string method,
            ReadOnlyMemory<byte> payload,
            ISerializer serializer,
            IInstanceRegistry registry,
            IBufferWriter<byte> output,
            CancellationToken ct = default)
        {
            _entered.TrySetResult();
            await _release.Task.ConfigureAwait(false);
        }

        public void Release() => _release.TrySetResult();
    }
}
