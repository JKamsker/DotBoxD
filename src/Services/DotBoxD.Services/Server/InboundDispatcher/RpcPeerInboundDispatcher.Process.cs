using DotBoxD.Services.Diagnostics;
using DotBoxD.Services.Peer.Inbound;
using DotBoxD.Services.Streaming.Frames;
using DotBoxD.Services.Streaming.Remote;

namespace DotBoxD.Services.Server;

internal sealed partial class RpcPeerInboundDispatcher
{
    private void StartRequest(RpcPeerInboundRequest inbound)
    {
        if (!TryEnterActiveRequest())
        {
            inbound.Frame.Dispose();
            ReleaseRequest(inbound);
            return;
        }

        _ = ProcessTrackedRequestAsync(inbound);
    }

    private async Task ProcessTrackedRequestAsync(RpcPeerInboundRequest inbound)
    {
        try
        {
            await ProcessRequestAsync(inbound).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            RpcDiagnostics.Report("Tracked inbound request failed", ex);
        }
        finally
        {
            CompleteActiveRequest();
        }
    }

    private async Task ProcessRequestAsync(RpcPeerInboundRequest inbound)
    {
        var releaseRequest = true;
        try
        {
            using (inbound.Frame)
            {
                var streaming = CreateStreamingContext(inbound);
                var response = await _responseBuilder.BuildAsync(
                    inbound.Request,
                    inbound.MessageId,
                    inbound.Body,
                    streaming,
                    inbound.Dispatcher,
                    inbound.CancellationToken,
                    inbound.GrantExpiry).ConfigureAwait(false);
                try
                {
                    var responseStream = response.Stream;
                    await RetireBeforeAnswerAsync(inbound, responseStream).ConfigureAwait(false);
                    if (responseStream is not null && !TryReserveResponseStream())
                    {
                        await streaming.AbandonResponseAsync().ConfigureAwait(false);
                        await RetireAsync(inbound).ConfigureAwait(false);
                        await SendResponseStreamLimitErrorAsync(inbound.MessageId).ConfigureAwait(false);
                        return;
                    }

                    try
                    {
                        inbound.CancellationToken.ThrowIfCancellationRequested();
                        await SendResponseFrameAsync(ref response, inbound.WriteToken).ConfigureAwait(false);
                    }
                    catch
                    {
                        if (responseStream is not null)
                        {
                            ReleaseResponseStream();
                            await streaming.AbandonResponseAsync().ConfigureAwait(false);
                        }

                        throw;
                    }

                    releaseRequest = await ShouldReleaseAfterResponseAsync(inbound, response.Stream, streaming)
                        .ConfigureAwait(false);
                }
                finally
                {
                    response.Dispose();
                }
            }
        }
        catch (OperationCanceledException) when (inbound.IsCancellationRequested)
        {
            // Work the caller cancelled sends no response frame, but at grant expiry the caller still waits.
            if (inbound.GrantExpiry is { CancelledRequest: true })
            {
                await RetireAsync(inbound).ConfigureAwait(false);
                await SendErrorSafelyAsync(inbound.MessageId, RpcErrors.CapabilityDenied()).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            await ReportDispatchFailureAsync(inbound, ex).ConfigureAwait(false);
        }
        finally
        {
            if (releaseRequest)
            {
                ReleaseRequest(inbound);
            }
        }
    }

    private async Task ReportDispatchFailureAsync(RpcPeerInboundRequest inbound, Exception error)
    {
        if (inbound.IsCancellationRequested && error is IOException or ObjectDisposedException)
        {
            // Closing the channel ended the write of an answer that nobody waits for any more.
            return;
        }

        _dispatchError(inbound, error);
        RpcDiagnostics.Report("Inbound request dispatch failed", error);
        await SendErrorSafelyAsync(inbound.MessageId, RpcErrors.FromException(error, _exceptionTransformer))
            .ConfigureAwait(false);
    }

    private async Task SendErrorSafelyAsync(int messageId, RpcError error)
    {
        try
        {
            using var errorFrame = _responseBuilder.BuildErrorFrame(messageId, error);
            await _sendAsync(errorFrame.Memory, _stopping.Token).ConfigureAwait(false);
        }
        catch
        {
            // Best-effort error response.
        }
    }

    // The call is over: end its streams before answering, while the caller still tracks the senders that must
    // acknowledge a StreamCancel. A streamed response may still read them, so they end with the response instead.
    // The cancels are sent even if the caller cancelled the call meanwhile: they are what stops its senders.
    private Task RetireBeforeAnswerAsync(RpcPeerInboundRequest inbound, RpcStreamAttachment? responseStream) =>
        responseStream is null ? RetireAsync(inbound) : Task.CompletedTask;

    private Task RetireAsync(RpcPeerInboundRequest inbound) =>
        inbound.InboundStreams is { } inboundStreams ? inboundStreams.RetireAsync(_stopping.Token) : Task.CompletedTask;

    private RpcStreamingContext CreateStreamingContext(RpcPeerInboundRequest inbound)
        => inbound.RequiresStreamingContext || inbound.Request.Streams is { Length: > 0 }
            ? new RpcStreamingContext(
                _streams,
                _serializer,
                inbound.CancellationToken,
                inbound.Request.Streams,
                inbound.InboundStreams)
            : RpcStreamingContext.Disabled;

    private ValueTask SendResponseFrameAsync(
        ref RpcDispatchResult response,
        CancellationToken cancellationToken)
    {
        if (_sendFrameAsync is not null &&
            response.TryDetachWriter(out var responseWriter))
        {
            try
            {
                return _sendFrameAsync(responseWriter, cancellationToken);
            }
            catch
            {
                responseWriter.Dispose();
                throw;
            }
        }

        return new ValueTask(_sendAsync(response.FrameMemory, cancellationToken));
    }

    private async ValueTask<bool> ShouldReleaseAfterResponseAsync(
        RpcPeerInboundRequest inbound,
        RpcStreamAttachment? responseStream,
        RpcStreamingContext streaming)
    {
        if (responseStream is null)
        {
            return true;
        }

        if (StartResponseStream(inbound, responseStream, streaming))
        {
            return false;
        }

        ReleaseResponseStream();
        await streaming.AbandonResponseAsync().ConfigureAwait(false);
        return true;
    }

    private bool StartResponseStream(
        RpcPeerInboundRequest inbound,
        RpcStreamAttachment stream,
        RpcStreamingContext streaming)
    {
        if (!TryEnterActiveStream())
        {
            return false;
        }

        _ = ProcessResponseStreamAsync(inbound, stream, streaming);
        return true;
    }

    private async Task ProcessResponseStreamAsync(
        RpcPeerInboundRequest inbound,
        RpcStreamAttachment stream,
        RpcStreamingContext streaming)
    {
        var registered = false;
        try
        {
            var outbound = _streams.RegisterOutbound(stream, inbound.CancellationToken, inbound.GrantExpiry);
            await using (outbound.ConfigureAwait(false))
            {
                registered = true;
                streaming.ReleaseResponseOwnership();
                outbound.Start();
                await outbound.WaitAsync().ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException ex) when (!registered || inbound.IsCancellationRequested)
        {
            if (!registered)
            {
                await streaming.AbandonResponseAsync().ConfigureAwait(false);
                await ReportExpiryBeforeRegistrationAsync(inbound, stream, ex).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            if (!registered)
            {
                await streaming.AbandonResponseAsync().ConfigureAwait(false);
            }

            _dispatchError(inbound, ex);
            RpcDiagnostics.Report("Inbound response stream failed", ex);
        }
        finally
        {
            ReleaseResponseStream();
            CompleteActiveStream();
            ReleaseRequest(inbound);
        }
    }

    // A registered stream's pump reports the expiry. A remote cancel seen by the registration was already
    // acknowledged there and carries no request token.
    private Task ReportExpiryBeforeRegistrationAsync(
        RpcPeerInboundRequest inbound,
        RpcStreamAttachment stream,
        OperationCanceledException cancellation) =>
        inbound.GrantExpiry is { CancelledRequest: true } && cancellation.CancellationToken == inbound.CancellationToken
            ? _streams.SendGrantExpiredAsync(stream.Handle.StreamId, inbound.WriteToken)
            : Task.CompletedTask;

    private void ReleaseRequest(RpcPeerInboundRequest inbound)
    {
        // Ends the streams this request registered (by receiver, so never a later stream reusing an id) and the
        // readers its handler abandoned, so their bytes return to the stream budget and pipe pumps finish.
        inbound.InboundStreams?.Retire();
        _activeInbound.Remove(inbound.MessageId, inbound.RequestCts);
        inbound.GrantExpiry?.Dispose();
        inbound.RequestCts?.Dispose();
    }
}
