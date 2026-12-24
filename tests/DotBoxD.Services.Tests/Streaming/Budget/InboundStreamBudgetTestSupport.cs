using System.Collections.Concurrent;
using DotBoxD.Codecs.MessagePack;
using DotBoxD.Services.Buffers;
using DotBoxD.Services.Protocol;
using DotBoxD.Services.Streaming.Core;
using DotBoxD.Services.Streaming.Frames;
using Xunit;

namespace DotBoxD.Services.Tests.Streaming.Budget;

/// <summary>A stream manager whose outbound StreamCredit frames are tallied per stream.</summary>
internal sealed class CreditRecordingStreams
{
    private readonly ConcurrentDictionary<int, int> _credits = new();

    public CreditRecordingStreams(long? maxBufferedBytes, int maxInboundStreamsPerPeer = 1024)
    {
        Manager = new RpcStreamManager(
            Serializer,
            SendAsync,
            exceptionTransformer: null,
            sendFrameAsync: null,
            maxInboundStreamsPerPeer,
            maxInboundItemElements: null,
            maxBufferedBytes);
    }

    public static MessagePackRpcSerializer Serializer { get; } = new();

    public RpcStreamManager Manager { get; }

    public long Reserved => Manager.InboundStreamReservedBytes;

    public int Credits(int streamId) => _credits.TryGetValue(streamId, out var count) ? count : 0;

    public int TotalCredits => _credits.Values.Sum();

    public RpcStreamReceiver RegisterRequestStream(int streamId)
    {
        var handle = Binary(streamId);
        Manager.RegisterInbound(new[] { handle }, CancellationToken.None);
        return Manager.GetRegisteredInbound(handle);
    }

    /// <summary>Claims a request stream the way a dispatched handler does.</summary>
    public RpcStreamReceiver Claim(int streamId)
    {
        var receiver = Manager.GetRegisteredInbound(Binary(streamId));
        receiver.ActivateCredit();
        return receiver;
    }

    /// <summary>Delivers one stream chunk whose whole frame is <paramref name="frameBytes"/> long.</summary>
    public bool Deliver(int streamId, int frameBytes) =>
        Manager.TryAcceptBudgetedItem(streamId, Frame(streamId, frameBytes), out _);

    public bool Deliver(int streamId, int frameBytes, out string? violation) =>
        Manager.TryAcceptBudgetedItem(streamId, Frame(streamId, frameBytes), out violation);

    /// <summary>Reads and consumes one buffered chunk, returning its credit.</summary>
    public static int ConsumeOne(RpcStreamReceiver receiver)
    {
        var read = receiver.ReadChunkAsync(CancellationToken.None);
        Assert.True(read.IsCompletedSuccessfully, "A buffered chunk should be readable synchronously.");
        using RpcStreamChunk chunk = read.Result!;
        return chunk.Payload.Length;
    }

    public static RpcStreamHandle Binary(int streamId) => new(streamId, RpcStreamKind.Binary);

    private static Payload Frame(int streamId, int frameBytes) =>
        MessageFramer.FrameToPayload(streamId, MessageType.StreamItem, new byte[frameBytes - MessageFramer.HeaderSize]);

    private Task SendAsync(ReadOnlyMemory<byte> frame, CancellationToken ct)
    {
        if (MessageFramer.TryReadFrameHeader(frame, out var streamId, out var type) &&
            type == MessageType.StreamCredit &&
            RpcRawFrame.TryReadInt32(frame, out var count))
        {
            _credits.AddOrUpdate(streamId, count, (_, current) => current + count);
        }

        return Task.CompletedTask;
    }
}
