using System.Buffers;
using DotBoxD.Codecs.MessagePack;
using DotBoxD.Services.Buffers;
using DotBoxD.Services.Peer;
using DotBoxD.Services.Protocol;
using DotBoxD.Services.Serialization;
using DotBoxD.Services.Server;
using DotBoxD.Services.Tests.Support;
using Xunit;
using static DotBoxD.Services.Tests.Coverage.Core.CoreInternalScenarioTestSupport;

namespace DotBoxD.Services.Tests.Peer;

/// <summary>
/// Regressions for an untrusted remote peer: (1) a request whose arguments are many one-byte elements
/// decoded into millions of host objects, since only wire bytes and nesting depth were bounded; (2) floods
/// of protocol violations were reported one by one but never disconnected the peer.
/// </summary>
public sealed class RpcPeerUntrustedPeerLimitTests
{
    [Fact]
    public void The_messagepack_serializer_counts_declared_elements_without_decoding()
    {
        var serializer = new MessagePackRpcSerializer();
        var payload = EmptyArrays(10_000);

        Assert.True(serializer.IsWithinElementBudget(payload, 10_000));
        Assert.False(serializer.IsWithinElementBudget(payload, 9_999));

        var flood = EmptyArrays(1_000_000);
        _ = serializer.IsWithinElementBudget(flood, 64 * 1024);
        var before = GC.GetAllocatedBytesForCurrentThread();
        Assert.False(serializer.IsWithinElementBudget(flood, 64 * 1024));
        Assert.True(GC.GetAllocatedBytesForCurrentThread() - before < 4 * 1024);
    }

    [Fact]
    public async Task A_request_over_the_decoded_element_budget_is_rejected_before_dispatch()
    {
        var serializer = NewSerializer();
        await using var connection = new ScriptedConnection();
        var dispatcher = new CountingDispatcher();
        var protocolError = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var peer = RpcPeer
            .Over(connection, serializer, new RpcPeerOptions { MaxInboundDecodedElements = 1_000 })
            .Provide((IServiceDispatcher)dispatcher)
            .Start();
        peer.ProtocolError += (_, e) => protocolError.TrySetResult(e.Message);

        connection.Enqueue(Request(serializer, 1, EmptyArrays(100_000)));
        Assert.Contains("element budget", await protocolError.Task.WaitAsync(Timeout5s), StringComparison.Ordinal);

        connection.Enqueue(Request(serializer, 2, EmptyArrays(10)));
        await dispatcher.Called.WaitAsync(Timeout5s);
        Assert.Equal(1, dispatcher.Calls);
    }

    [Fact]
    public async Task A_flood_of_protocol_violations_disconnects_the_peer()
    {
        await using var connection = new ScriptedConnection();
        var disconnected = new TaskCompletionSource<Exception?>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var peer = RpcPeer
            .Over(connection, NewSerializer(), new RpcPeerOptions { MaxProtocolErrorsPerSecond = 10 })
            .Start();
        peer.Disconnected += (_, e) => disconnected.TrySetResult(e.Error);

        // Cancels for requests that never existed: silent individually, a violation in bulk.
        for (var i = 1; i <= 50; i++)
        {
            connection.Enqueue(MessageFramer.FrameToPayload(i, MessageType.Cancel, ReadOnlySpan<byte>.Empty));
        }

        var error = await disconnected.Task.WaitAsync(Timeout5s);
        Assert.IsType<InvalidDataException>(error);
    }

    [Fact]
    public async Task Without_a_limit_violations_are_only_reported()
    {
        await using var connection = new ScriptedConnection();
        var errors = 0;
        await using var peer = RpcPeer.Over(connection, NewSerializer()).Start();
        peer.ProtocolError += (_, _) => Interlocked.Increment(ref errors);

        for (var i = 1; i <= 50; i++)
        {
            connection.Enqueue(MessageFramer.FrameToPayload(i, MessageType.StreamItem, ReadOnlySpan<byte>.Empty));
        }

        await connection.WaitForReceiveCountAsync(50, Timeout5s);
        await Task.Delay(TimeSpan.FromMilliseconds(100));
        Assert.True(peer.IsConnected);
        Assert.Equal(50, Volatile.Read(ref errors));
    }

    private static byte[] EmptyArrays(int count)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var writer = new global::MessagePack.MessagePackWriter(buffer);
        writer.WriteArrayHeader(count);
        for (var i = 0; i < count; i++)
        {
            writer.WriteArrayHeader(0);
        }

        writer.Flush();
        return buffer.WrittenSpan.ToArray();
    }

    private static Payload Request(ISerializer serializer, int messageId, byte[] body)
        => MessageFramer.FrameMessage(
            serializer,
            messageId,
            MessageType.Request,
            new RpcRequest { MessageId = messageId, ServiceName = CountingDispatcher.Service, MethodName = "Op" },
            body);

    private sealed class CountingDispatcher : IServiceDispatcher
    {
        public const string Service = "Counting";

        private readonly TaskCompletionSource<bool> _called = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _calls;

        public string ServiceName => Service;

        public int Calls => Volatile.Read(ref _calls);

        public Task Called => _called.Task;

        public Task DispatchAsync(
            string method,
            ReadOnlyMemory<byte> payload,
            ISerializer serializer,
            IInstanceRegistry registry,
            IBufferWriter<byte> output,
            CancellationToken ct = default)
        {
            Interlocked.Increment(ref _calls);
            _called.TrySetResult(true);
            return Task.CompletedTask;
        }
    }
}
