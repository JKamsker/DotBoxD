using System.Buffers;
using System.Collections.Concurrent;
using DotBoxD.Codecs.MessagePack;
using DotBoxD.Services.Buffers;
using DotBoxD.Services.Peer;
using DotBoxD.Services.Protocol;
using DotBoxD.Services.Serialization;
using DotBoxD.Services.Server;
using DotBoxD.Services.Tests.Support;
using DotBoxD.Services.Transport;
using Xunit;

namespace DotBoxD.Services.Tests.Peer.Hardening;

/// <summary>
/// A cancel can cross the answer it no longer needs, in either direction. Those frames are not violations, so canceling
/// many calls at once must not disconnect the peer; more of them than calls that ended still must.
/// </summary>
public sealed class RpcPeerLateCancelCrossingTests
{
    private const int Calls = 50;
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(10);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Late_answers_to_abandoned_calls_are_not_violations_but_more_of_them_are(bool timeOut)
    {
        await using var connection = new ScriptedConnection();
        var sent = new SentFrameRecorder(connection);
        var options = timeOut
            ? new RpcPeerOptions { MaxProtocolErrorsPerSecond = 10, RequestTimeout = TimeSpan.FromMilliseconds(100) }
            : new RpcPeerOptions { MaxProtocolErrorsPerSecond = 10 };
        await using var peer = RpcPeer.Over(sent, new MessagePackRpcSerializer(), options).Start();
        var (errors, disconnected) = Observe(peer);
        using var cancellation = new CancellationTokenSource();
        var calls = Enumerable.Range(0, Calls)
            .Select(_ => peer.InvokeStreamAsync("Svc", "Run", cancellation.Token))
            .ToArray();
        if (!timeOut)
        {
            cancellation.Cancel();
        }

        foreach (var call in calls)
        {
            Assert.NotNull(await Record.ExceptionAsync(() => call.WaitAsync(TestTimeout)));
        }

        for (var id = 1; id <= Calls; id++)
        {
            connection.Enqueue(StreamingResponse(id));
            connection.Enqueue(MessageFramer.FrameToPayload(id, MessageType.StreamComplete, ReadOnlySpan<byte>.Empty));
        }

        await connection.WaitForReceiveAttemptAsync((2 * Calls) + 1, TestTimeout);
        Assert.Empty(errors);
        // The cancel frame of a call can be dropped, so each unread stream is stopped by its own.
        Assert.Equal(Enumerable.Range(1, Calls), sent.StreamCancels);
        Assert.False(disconnected.IsCompleted);

        for (var id = 1; id <= Calls; id++)
        {
            connection.Enqueue(StreamingResponse(id));
        }

        Assert.IsType<InvalidDataException>(await disconnected.WaitAsync(TestTimeout));
    }

    [Fact]
    public async Task Data_for_the_stream_of_a_late_answer_is_still_a_violation()
    {
        await using var connection = new ScriptedConnection();
        await using var peer = RpcPeer.Over(connection, new MessagePackRpcSerializer()).Start();
        var (errors, _) = Observe(peer);
        using var cancellation = new CancellationTokenSource();
        var call = peer.InvokeStreamAsync("Svc", "Run", cancellation.Token);
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call.WaitAsync(TestTimeout));

        connection.Enqueue(StreamingResponse(1));
        connection.Enqueue(MessageFramer.FrameToPayload(1, MessageType.StreamItem, [1]));

        await connection.WaitForReceiveAttemptAsync(3, TestTimeout);
        Assert.Single(errors);
    }

    [Fact]
    public async Task Late_cancels_of_answered_requests_are_not_violations_but_more_of_them_are()
    {
        await using var connection = new ScriptedConnection();
        await using var peer = RpcPeer
            .Over(connection, new MessagePackRpcSerializer(), new RpcPeerOptions { MaxProtocolErrorsPerSecond = 10 })
            .Provide(new InstantDispatcher())
            .Start();
        var (_, disconnected) = Observe(peer);
        for (var id = 1; id <= Calls; id++)
        {
            connection.Enqueue(MessageFramer.FrameMessage(
                new MessagePackRpcSerializer(),
                id,
                MessageType.Request,
                new RpcRequest { MessageId = id, ServiceName = "Svc", MethodName = "Run" },
                ReadOnlySpan<byte>.Empty));
        }

        await connection.WaitForReceiveAttemptAsync(Calls + 1, TestTimeout);
        EnqueueCancels(connection, firstId: 1, Calls);
        await connection.WaitForReceiveAttemptAsync((2 * Calls) + 1, TestTimeout);
        Assert.False(disconnected.IsCompleted);

        // Ids that never ran, so however many requests were still finishing above, at most Calls of these are forgiven.
        EnqueueCancels(connection, firstId: 1_000, 2 * Calls);
        Assert.IsType<InvalidDataException>(await disconnected.WaitAsync(TestTimeout));
    }

    private static void EnqueueCancels(ScriptedConnection connection, int firstId, int count)
    {
        for (var id = firstId; id < firstId + count; id++)
        {
            connection.Enqueue(MessageFramer.FrameToPayload(id, MessageType.Cancel, ReadOnlySpan<byte>.Empty));
        }
    }

    private static (List<string> Errors, Task<Exception?> Disconnected) Observe(RpcPeer peer)
    {
        var errors = new List<string>();
        var disconnected = new TaskCompletionSource<Exception?>(TaskCreationOptions.RunContinuationsAsynchronously);
        peer.ProtocolError += (_, e) => errors.Add(e.Message);
        peer.Disconnected += (_, e) => disconnected.TrySetResult(e.Error);
        return (errors, disconnected.Task);
    }

    private static Payload StreamingResponse(int id) => MessageFramer.FrameMessage(
        new MessagePackRpcSerializer(),
        id,
        MessageType.Response,
        new RpcResponse { MessageId = id, IsSuccess = true, Stream = new RpcStreamHandle(id, RpcStreamKind.Binary) },
        ReadOnlySpan<byte>.Empty);

    private sealed class SentFrameRecorder(IRpcChannel inner) : IRpcChannel
    {
        public ConcurrentQueue<int> StreamCancels { get; } = new();

        public bool IsConnected => inner.IsConnected;

        public string RemoteEndpoint => inner.RemoteEndpoint;

        public Task SendAsync(ReadOnlyMemory<byte> data, CancellationToken ct = default)
        {
            if (MessageFramer.TryReadFrameHeader(data, out var id, out var type) && type == MessageType.StreamCancel)
            {
                StreamCancels.Enqueue(id);
            }

            return inner.SendAsync(data, ct);
        }

        public Task<Payload> ReceiveAsync(CancellationToken ct = default) => inner.ReceiveAsync(ct);

        public ValueTask DisposeAsync() => inner.DisposeAsync();
    }

    private sealed class InstantDispatcher : IServiceDispatcher
    {
        public string ServiceName => "Svc";

        public Task DispatchAsync(
            string method,
            ReadOnlyMemory<byte> payload,
            ISerializer serializer,
            IInstanceRegistry registry,
            IBufferWriter<byte> output,
            CancellationToken ct = default) =>
            Task.CompletedTask;
    }
}
