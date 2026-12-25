using DotBoxD.Services.Buffers;
using DotBoxD.Services.Client;
using DotBoxD.Services.Peer.Inbound;
using DotBoxD.Services.Protocol;
using DotBoxD.Services.Server;
using DotBoxD.Services.Streaming.Core;
using DotBoxD.Services.Streaming.Frames;
using DotBoxD.Services.Transport;

namespace DotBoxD.Services.Peer;

internal sealed class RpcPeerFrameProcessor
{
    private readonly RpcPeerInboundDispatcher _inbound;
    private readonly RpcPeerOutboundInvoker _outbound;
    private readonly RpcStreamManager _streams;
    private readonly RpcPeerProtocolViolationGate _violations;

    public RpcPeerFrameProcessor(
        RpcPeerInboundDispatcher inbound,
        RpcPeerOutboundInvoker outbound,
        RpcStreamManager streams,
        Action<int, MessageType, string, Exception?> protocolError)
        : this(inbound, outbound, streams, new RpcPeerProtocolViolationGate(maxPerSecond: null, protocolError))
    {
    }

    public RpcPeerFrameProcessor(
        RpcPeerInboundDispatcher inbound,
        RpcPeerOutboundInvoker outbound,
        RpcStreamManager streams,
        RpcPeerProtocolViolationGate violations)
    {
        _inbound = inbound;
        _outbound = outbound;
        _streams = streams;
        _violations = violations;
    }

    public ValueTask<bool> ShouldDisposeAsync(RpcFrame frame, CancellationToken ct)
    {
        // Fails the read loop (a remote-close style disconnect) once the peer exceeded its violation budget.
        _violations.ThrowIfExceeded();
        if (!MessageFrameReader.TryReadFrameHeaderUnchecked(frame.Memory, out var messageId, out var messageType))
        {
            _violations.Report(0, default, "Malformed frame header.", null);
            return new ValueTask<bool>(true);
        }

        return messageType switch
        {
            MessageType.Response or MessageType.Error => HandleResponse(frame, messageId),
            MessageType.Request => HandleRequestAsync(frame, messageId, ct),
            MessageType.Cancel => HandleCancel(frame, messageId, messageType),
            _ => HandleStreamingOrUnknown(frame, messageId, messageType),
        };
    }

    private ValueTask<bool> HandleStreamingOrUnknown(
        RpcFrame frame,
        int messageId,
        MessageType messageType) =>
        messageType switch
        {
            MessageType.StreamCancel => HandleStreamCancel(frame, messageId, messageType),
            MessageType.StreamItem => HandleStreamItem(frame, messageId, messageType),
            MessageType.StreamComplete => HandleStreamComplete(frame, messageId, messageType),
            MessageType.StreamError => HandleStreamError(frame, messageId, messageType),
            MessageType.StreamCredit => HandleStreamCredit(frame, messageId, messageType),
            _ => HandleUnknown(messageId, messageType),
        };

    private ValueTask<bool> HandleResponse(RpcFrame frame, int messageId)
    {
        if (_outbound.TryCompleteResponse(messageId, frame, out var excused))
        {
            return new ValueTask<bool>(false);
        }

        // A late response to a canceled or timed-out call is normal; an unsolicited one is not.
        if (!excused)
        {
            _violations.Count();
        }

        return new ValueTask<bool>(true);
    }

    private async ValueTask<bool> HandleRequestAsync(
        RpcFrame frame,
        int messageId,
        CancellationToken ct)
        => !await _inbound.AcceptRequestAsync(frame, messageId, ct).ConfigureAwait(false);

    private ValueTask<bool> HandleCancel(
        RpcFrame frame,
        int messageId,
        MessageType messageType)
    {
        if (messageId == 0 || frame.Length != MessageFramer.HeaderSize)
        {
            _violations.Report(messageId, messageType, "Malformed cancel frame.", null);
            return new ValueTask<bool>(true);
        }

        if (!_inbound.Cancel(messageId))
        {
            // Cancels that crossed a request's end are taken as late, so this one names no request that ever ran.
            _violations.Count();
        }

        return new ValueTask<bool>(true);
    }

    private ValueTask<bool> HandleStreamCancel(
        RpcFrame frame,
        int messageId,
        MessageType messageType)
    {
        if (!RpcStreamControlFrameReader.TryRead(frame.Memory, MessageType.StreamCancel, out var streamCancelId))
        {
            _violations.Report(messageId, messageType, "Malformed stream cancel frame.", null);
            return new ValueTask<bool>(true);
        }

        if (!_streams.CancelOutbound(streamCancelId))
        {
            ReportUnknownOutboundStream(messageId, messageType);
        }

        return new ValueTask<bool>(true);
    }

    private ValueTask<bool> HandleStreamItem(
        RpcFrame frame,
        int messageId,
        MessageType messageType)
    {
        if (messageId == 0)
        {
            _violations.Report(messageId, messageType, "Malformed stream item frame.", null);
            return new ValueTask<bool>(true);
        }

        var itemFrame = frame.DetachPayload();
        if (_streams.TryAcceptBudgetedItem(messageId, itemFrame, out var violation))
        {
            if (violation is not null)
            {
                _violations.Report(messageId, messageType, violation, null);
            }

            return new ValueTask<bool>(false);
        }

        itemFrame.Dispose();
        _violations.Report(messageId, messageType, "Unknown stream id.", null);
        return new ValueTask<bool>(true);
    }

    private ValueTask<bool> HandleStreamComplete(
        RpcFrame frame,
        int messageId,
        MessageType messageType)
    {
        if (!RpcStreamCompleteFrameReader.TryRead(frame.Memory, out var streamId))
        {
            _violations.Report(messageId, messageType, "Malformed stream complete frame.", null);
            return new ValueTask<bool>(true);
        }

        if (!_streams.TryCompleteInbound(streamId))
        {
            _violations.Report(messageId, messageType, "Unknown stream id.", null);
        }

        return new ValueTask<bool>(true);
    }

    private ValueTask<bool> HandleStreamError(
        RpcFrame frame,
        int messageId,
        MessageType messageType)
    {
        if (!_streams.TryCompleteInboundError(frame.Memory, out var malformed))
        {
            var message = malformed ? "Malformed stream error frame." : "Unknown stream id.";
            _violations.Report(messageId, messageType, message, null);
        }

        return new ValueTask<bool>(true);
    }

    private ValueTask<bool> HandleStreamCredit(
        RpcFrame frame,
        int messageId,
        MessageType messageType)
    {
        if (!_streams.TryAddCredit(frame.Memory, out var unknownStream))
        {
            _violations.Report(messageId, messageType, "Malformed stream credit frame.", null);
        }
        else if (unknownStream)
        {
            ReportUnknownOutboundStream(messageId, messageType);
        }

        return new ValueTask<bool>(true);
    }

    // A credit or cancel can cross this side ending the stream, so a few per ended stream are taken as late; past
    // that allowance a frame naming no outbound stream is a violation like any other frame for an unknown stream.
    private void ReportUnknownOutboundStream(int messageId, MessageType messageType)
    {
        if (!_streams.TryForgiveLateControlFrame())
        {
            _violations.Report(messageId, messageType, "Unknown stream id.", null);
        }
    }

    private ValueTask<bool> HandleUnknown(int messageId, MessageType messageType)
    {
        _violations.Report(messageId, messageType, "Unknown message type.", null);
        return new ValueTask<bool>(true);
    }

    public ValueTask<bool> ShouldDisposeAsync(Payload frame, CancellationToken ct) =>
        ShouldDisposeAsync(new RpcFrame(frame), ct);
}
