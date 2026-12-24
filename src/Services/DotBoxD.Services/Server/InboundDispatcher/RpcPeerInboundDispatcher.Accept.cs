using DotBoxD.Services.Buffers;
using DotBoxD.Services.Diagnostics;
using DotBoxD.Services.Exceptions;
using DotBoxD.Services.Peer;
using DotBoxD.Services.Peer.Inbound;
using DotBoxD.Services.Protocol;
using DotBoxD.Services.Serialization;
using DotBoxD.Services.Streaming.Core;
using DotBoxD.Services.Streaming.Remote;
using DotBoxD.Services.Transport;

namespace DotBoxD.Services.Server;

internal sealed partial class RpcPeerInboundDispatcher
{
    public async ValueTask<bool> AcceptRequestAsync(
        RpcFrame frame,
        int messageId,
        CancellationToken loopCt)
    {
        if (Volatile.Read(ref _stopped) != 0)
        {
            return false;
        }

        if (!TryCreateInboundRequest(frame, messageId, loopCt, out var inbound, out var protocolError, out var protocolException))
        {
            if (protocolError is not null)
            {
                _protocolError(messageId, MessageType.Request, protocolError, protocolException);
                using var errorFrame = _responseBuilder.BuildProtocolErrorFrame(messageId, protocolError);
                await _sendAsync(errorFrame.Memory, loopCt).ConfigureAwait(false);
            }

            return false;
        }

        if (inbound.Dispatcher is null && inbound.Request.Streams is { Length: > 0 } unresolved)
        {
            // Before the not-found answer, so the caller still tracks the senders that must acknowledge the cancel.
            await _streams.CancelUnresolvedInboundAsync(unresolved, loopCt).ConfigureAwait(false);
        }

        if (_queue is null)
        {
            StartRequest(inbound);
            return true;
        }

        inbound = inbound.MaterializePayloadFrame();
        InboundEnqueueResult result;
        try
        {
            result = await _queue.EnqueueAsync(inbound, loopCt).ConfigureAwait(false);
        }
        catch
        {
            inbound.Frame.Dispose();
            throw;
        }

        if (result != InboundEnqueueResult.Accepted)
        {
            // Materialization may have invalidated the read loop's writer-backed alias, so this
            // dispatcher owns cleanup for any frame that the queue did not accept.
            inbound.Frame.Dispose();
        }

        if (result == InboundEnqueueResult.Dropped)
        {
            RpcTelemetry.QueueSaturated();
            await SendQueueFullErrorAsync(messageId, loopCt).ConfigureAwait(false);
        }

        return result == InboundEnqueueResult.Accepted;
    }

    public ValueTask<bool> AcceptRequestAsync(
        Payload frame,
        int messageId,
        CancellationToken loopCt) =>
        AcceptRequestAsync(new RpcFrame(frame), messageId, loopCt);

    private async Task SendQueueFullErrorAsync(int messageId, CancellationToken ct)
    {
        try
        {
            using var errorFrame = _responseBuilder.BuildErrorFrame(messageId, RpcErrors.QueueFull());
            await _sendAsync(errorFrame.Memory, ct).ConfigureAwait(false);
        }
        catch
        {
            // Best-effort: callers still fall back to their timeout if this cannot be sent.
        }
    }

    private bool TryCreateInboundRequest(
        RpcFrame frame,
        int messageId,
        CancellationToken loopCt,
        out RpcPeerInboundRequest inbound,
        out string? protocolError,
        out Exception? protocolException)
    {
        inbound = default;
        protocolException = null;
        if (!RpcPeerInboundRequestReader.TryRead(
            frame,
            _serializer,
            messageId,
            out var request,
            out var payload,
            out protocolError,
            out protocolException))
        {
            return false;
        }

        if (!TryValidateRequestLimits(request, payload, out protocolError))
        {
            return false;
        }

        if (loopCt.IsCancellationRequested)
        {
            protocolError = null;
            return false;
        }

        var dispatcher = _responseBuilder.ResolveDispatcher(request, out var requiresStreamingContext);
        if (!RpcInboundStreamShape.TryValidate(dispatcher, request.MethodName, request.Streams, out protocolError))
        {
            return false;
        }

        var requestCts = CreateRequestCancellationSource(request, requiresStreamingContext);
        if (!TryTrackInboundRequest(messageId, requestCts, out protocolError))
        {
            return false;
        }

        if (RequestAcceptanceStopped(loopCt))
        {
            RemoveTrackedInboundRequest(messageId, requestCts);
            protocolError = null;
            return false;
        }

        RpcStreamReceiver[]? receivers;
        try
        {
            // A request for an unknown or unavailable service is answered with the usual not-found (or
            // inbound-rejected) error, so its declared streams are never registered or credited; they are
            // tombstoned instead (CancelUnresolvedInboundAsync) so an empty or failing source's terminal frame is
            // no violation.
            receivers = dispatcher is null
                ? null
                : _streams.RegisterInbound(request.Streams, requestCts?.Token ?? CancellationToken.None);
        }
        catch (ServiceProtocolException ex)
        {
            RemoveTrackedInboundRequest(messageId, requestCts);
            protocolError = ex.Message;
            protocolException = ex;
            return false;
        }

        inbound = new RpcPeerInboundRequest(
            frame,
            request,
            messageId,
            payload,
            requestCts,
            dispatcher,
            requiresStreamingContext,
            receivers is null ? null : new RpcRequestInboundStreams(_streams, receivers),
            CreateGrantExpiry(requestCts));
        return true;
    }

    private bool TryValidateRequestLimits(RpcRequest request, ReadOnlyMemory<byte> payload, out string? protocolError)
    {
        // Bound decoded size before any argument (or capability check that needs them) is materialized.
        if (_maxInboundDecodedElements is { } maxElements &&
            _serializer is IPayloadElementBudget budget &&
            !budget.IsWithinElementBudget(payload, maxElements))
        {
            protocolError = "Request arguments exceed the inbound decoded element budget.";
            return false;
        }

        return RpcStreamValidation.TryValidateInboundHandles(
            request.Streams,
            _maxInboundStreamsPerRequest,
            out protocolError);
    }

    private CancellationTokenSource? CreateRequestCancellationSource(
        RpcRequest request,
        bool requiresStreamingContext)
    {
        if (!RequestNeedsCancellationSource(request, requiresStreamingContext))
        {
            return null;
        }

        var revocationToken = _capabilitySession?.RevocationToken ?? default;
        return revocationToken.CanBeCanceled
            ? CancellationTokenSource.CreateLinkedTokenSource(revocationToken)
            : new CancellationTokenSource();
    }

    private RpcGrantExpiry? CreateGrantExpiry(CancellationTokenSource? requestCts)
        => _capabilitySession is null || requestCts is null ? null : new RpcGrantExpiry(requestCts, _stopping.Token);

    private bool RequestNeedsCancellationSource(RpcRequest request, bool requiresStreamingContext)
        => !_disableInboundRequestCancellation ||
           request.Streams is not null ||
           requiresStreamingContext ||
           _capabilitySession is not null;

    private bool TryTrackInboundRequest(
        int messageId,
        CancellationTokenSource? requestCts,
        out string? protocolError)
    {
        if (_activeInbound.TryAdd(messageId, requestCts))
        {
            protocolError = null;
            return true;
        }

        requestCts?.Dispose();
        protocolError = "Duplicate request message id.";
        return false;
    }

    private bool RequestAcceptanceStopped(CancellationToken loopCt)
        => Volatile.Read(ref _stopped) != 0 || loopCt.IsCancellationRequested;

    private void RemoveTrackedInboundRequest(int messageId, CancellationTokenSource? requestCts)
    {
        _activeInbound.Remove(messageId, requestCts);
        requestCts?.Dispose();
    }
}
