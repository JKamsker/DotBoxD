using DotBoxD.Codecs.MessagePack;
using DotBoxD.Services.Buffers;
using DotBoxD.Services.Client;
using DotBoxD.Services.Peer;
using DotBoxD.Services.Protocol;
using DotBoxD.Services.Server;
using DotBoxD.Services.Streaming.Core;
using DotBoxD.Services.Streaming.Frames;
using DotBoxD.Services.Tests.Support;
using Xunit;

namespace DotBoxD.Services.Tests.Peer.Hardening;

/// <summary>
/// Credit and cancel frames name this side's outbound streams. Frames for ids that name no stream were accepted
/// silently, so a remote could send them without limit; past what streams that really ended can explain, they now
/// count as protocol violations.
/// </summary>
public sealed class RpcPeerUnknownStreamControlTests
{
    private static readonly TimeSpan Timeout5s = TimeSpan.FromSeconds(5);

    [Theory]
    [InlineData(MessageType.StreamCredit)]
    [InlineData(MessageType.StreamCancel)]
    public async Task A_flood_of_control_frames_for_streams_that_never_existed_disconnects_the_peer(MessageType type)
    {
        await using var connection = new ScriptedConnection();
        var disconnected = new TaskCompletionSource<Exception?>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var peer = RpcPeer
            .Over(connection, new MessagePackRpcSerializer(), new RpcPeerOptions { MaxProtocolErrorsPerSecond = 10 })
            .Start();
        peer.Disconnected += (_, e) => disconnected.TrySetResult(e.Error);

        for (var streamId = 1; streamId <= 50; streamId++)
        {
            connection.Enqueue(ControlFrame(type, streamId));
        }

        Assert.IsType<InvalidDataException>(await disconnected.Task.WaitAsync(Timeout5s));
    }

    [Fact]
    public async Task Control_frames_that_cross_a_stream_ending_are_not_violations()
    {
        var serializer = new MessagePackRpcSerializer();
        var streams = new RpcStreamManager(serializer, SendNoopAsync, exceptionTransformer: null);
        var protocolErrors = new List<string>();
        var processor = CreateProcessor(serializer, streams, protocolErrors);
        var handle = streams.ReserveOutbound(RpcStreamKind.Binary);
        var outbound = streams.RegisterOutbound(
            RpcStreamAttachment.FromStream(handle, new MemoryStream()),
            CancellationToken.None);

        // This side ends the stream while the remote, not having seen that yet, returns its whole credit window one
        // frame at a time and then cancels the stream.
        await outbound.DisposeAsync();
        Assert.Equal(0, streams.OutboundSenderCount);
        for (var i = 0; i < RpcStreamManager.WindowSize; i++)
        {
            await ProcessAsync(processor, ControlFrame(MessageType.StreamCredit, handle.StreamId));
        }

        await ProcessAsync(processor, ControlFrame(MessageType.StreamCancel, handle.StreamId));
        Assert.Empty(protocolErrors);

        // One frame more than a stream can explain is a violation.
        await ProcessAsync(processor, ControlFrame(MessageType.StreamCredit, handle.StreamId));
        Assert.Equal($"{handle.StreamId}:{MessageType.StreamCredit}:Unknown stream id.", Assert.Single(protocolErrors));
    }

    private static Payload ControlFrame(MessageType type, int streamId) => type == MessageType.StreamCredit
        ? RpcRawFrame.FrameInt32(streamId, MessageType.StreamCredit, 1)
        : MessageFramer.FrameToPayload(streamId, MessageType.StreamCancel, ReadOnlySpan<byte>.Empty);

    private static async Task ProcessAsync(RpcPeerFrameProcessor processor, Payload frame)
    {
        using (frame)
        {
            Assert.True(await processor.ShouldDisposeAsync(frame, CancellationToken.None));
        }
    }

    private static RpcPeerFrameProcessor CreateProcessor(
        MessagePackRpcSerializer serializer,
        RpcStreamManager streams,
        List<string> protocolErrors)
    {
        var inbound = new RpcPeerInboundDispatcher(
            serializer,
            new RpcPeerOptions(),
            streams,
            SendNoopAsync,
            protocolError: static (_, _, _, _) => { },
            dispatchError: static (_, _) => { });
        var outbound = new RpcPeerOutboundInvoker(
            serializer,
            new RpcPeerOptions(),
            ensureStarted: static () => { },
            SendNoopAsync,
            streams);
        return new RpcPeerFrameProcessor(
            inbound,
            outbound,
            streams,
            (id, type, message, _) => protocolErrors.Add($"{id}:{type}:{message}"));
    }

    private static Task SendNoopAsync(ReadOnlyMemory<byte> frame, CancellationToken ct) => Task.CompletedTask;
}
