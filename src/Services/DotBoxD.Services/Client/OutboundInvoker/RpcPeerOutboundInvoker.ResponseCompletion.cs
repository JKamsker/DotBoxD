using DotBoxD.Services.Buffers;
using DotBoxD.Services.Exceptions;
using DotBoxD.Services.Protocol;
using DotBoxD.Services.Streaming.Core;
using DotBoxD.Services.Transport;

namespace DotBoxD.Services.Client;

internal sealed partial class RpcPeerOutboundInvoker
{
    public bool TryCompleteResponse(int messageId, RpcFrame frame) =>
        TryCompleteResponse(messageId, frame, out _);

    /// <summary>
    /// Completes the call a response answers. When it returns false, <paramref name="excused"/> tells whether that is
    /// no fault of the remote: the response may have crossed this side giving up on the call, or this side has no room
    /// for its stream.
    /// </summary>
    public bool TryCompleteResponse(int messageId, RpcFrame frame, out bool excused)
    {
        excused = false;
        if (!MessageFramer.TryReadFrame(frame.Memory, out _, out var messageType, out var envelope, out var payload))
        {
            FailPending(messageId, "Malformed response frame.");
            return false;
        }

        if (!TryReadResponseEnvelope(messageId, envelope, out var response))
        {
            return false;
        }

        if (!ValidateResponseFrame(messageId, messageType, payload.Length, response))
        {
            return false;
        }

        // Bound decoded size before the result is materialized; returning false counts as a protocol violation.
        if (_responseElementBudget is { } budget &&
            !budget.IsWithinElementBudget(payload, _maxResponseElements))
        {
            FailPending(messageId, "Response exceeds the inbound decoded element budget.");
            return false;
        }

        if (!_pending.TryTake(messageId, out var completion))
        {
            excused = TryForgiveLateResponse(response);
            return false;
        }

        RpcStreamReceiver? stream = null;
        try
        {
            stream = RegisterResponseStream(completion, response, ref excused);
            return SetResponse(completion, response, payload, frame, stream);
        }
        catch (Exception ex)
        {
            stream?.Cancel();
            completion.SetError(ex);
            return false;
        }
    }

    private RpcStreamReceiver? RegisterResponseStream(
        IPendingResponse completion,
        RpcResponse response,
        ref bool excused)
    {
        if (response.Stream is not { } handle)
        {
            return null;
        }

        if (!completion.RegistersStreamingResponse)
        {
            // The call fails: it expected no stream. Without this the remote would keep it open for the connection.
            _streams.RefuseInbound(handle);
            return null;
        }

        try
        {
            return _streams.RegisterInboundResponse(handle, CancellationToken.None);
        }
        catch (ServiceProtocolException)
        {
            excused = _streams.RefuseInbound(handle);
            throw;
        }
    }

    private bool TryForgiveLateResponse(RpcResponse response)
    {
        if (!_pending.LateResponses.TryConsume())
        {
            return false;
        }

        if (response.Stream is { } unread)
        {
            _streams.RefuseInbound(unread);
        }

        return true;
    }

    private bool SetResponse(
        IPendingResponse completion,
        RpcResponse response,
        ReadOnlyMemory<byte> payload,
        RpcFrame frame,
        RpcStreamReceiver? stream)
    {
        var ownsMaterializedFrame = false;
        try
        {
            if (completion.RegistersStreamingResponse && frame.IsWriterBacked)
            {
                frame = frame.MaterializePayloadOwner();
                ownsMaterializedFrame = true;
            }

            var accepted = completion.TrySetResponse(response, payload, frame, stream, _serializer);
            ownsMaterializedFrame &= !accepted;
            return accepted;
        }
        finally
        {
            if (ownsMaterializedFrame)
            {
                frame.Dispose();
            }
        }
    }

    private bool TryReadResponseEnvelope(int messageId, ReadOnlyMemory<byte> envelope, out RpcResponse response)
    {
        try
        {
            response = _serializer.Deserialize<RpcResponse>(envelope);
            return true;
        }
        catch
        {
            response = default;
            FailPending(messageId, "Malformed response envelope.");
            return false;
        }
    }

    private bool ValidateResponseFrame(
        int messageId,
        MessageType messageType,
        int payloadLength,
        RpcResponse response)
    {
        if (response.MessageId != messageId)
        {
            FailPending(messageId, "Response envelope message id does not match frame header.");
            return false;
        }

        if (messageType == MessageType.Error && response.IsSuccess)
        {
            FailPending(messageId, "Malformed error response frame.");
            return false;
        }

        if (messageType == MessageType.Error && payloadLength != 0)
        {
            FailPending(messageId, "Error response payload is not allowed.");
            return false;
        }

        return true;
    }

    private void FailPending(int messageId, string message)
        => _pending.TryFail(messageId, new ServiceProtocolException(message));

    public bool TryCompleteResponse(int messageId, Payload frame) =>
        TryCompleteResponse(messageId, new RpcFrame(frame));

    private TResponse DeserializeNonStreamingResponse<TResponse>(ReceivedResponse received)
    {
        EnsureNonStreamingResponse(received);
        return _serializer.Deserialize<TResponse>(received.Payload);
    }

    private static void EnsureNonStreamingResponse(ReceivedResponse received)
    {
        if (received.Response.Stream is not null)
        {
            throw new ServiceProtocolException(
                "Response opened a stream for a non-streaming invocation.");
        }
    }

    private static void EnsureNoResponsePayload(ReceivedResponse received)
    {
        EnsureNonStreamingResponse(received);
        if (received.Payload.Length != 0)
        {
            throw new ServiceProtocolException(
                "Response payload is not allowed for a no-response invocation.");
        }
    }
}
