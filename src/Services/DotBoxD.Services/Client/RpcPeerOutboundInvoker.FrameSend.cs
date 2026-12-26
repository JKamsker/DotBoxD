using DotBoxD.Services.Buffers;
using DotBoxD.Services.Diagnostics;
using DotBoxD.Services.Exceptions;
using DotBoxD.Services.Streaming.Core;

namespace DotBoxD.Services.Client;

internal sealed partial class RpcPeerOutboundInvoker
{
    private ValueTask SendOwnedFrameAsync(PooledBufferWriter frame, CancellationToken ct)
    {
        try
        {
            ct.ThrowIfCancellationRequested();
        }
        catch
        {
            frame.Dispose();
            throw;
        }

        if (_sendFrameAsync is { } sendFrameAsync)
        {
            try
            {
                return sendFrameAsync(frame, ct);
            }
            catch
            {
                frame.Dispose();
                throw;
            }
        }

        return SendOwnedFrameByMemoryAsync(frame, ct);
    }

    private async ValueTask SendOwnedFrameByMemoryAsync(PooledBufferWriter frame, CancellationToken ct)
    {
        try
        {
            await _sendAsync(frame.WrittenMemory, ct).ConfigureAwait(false);
        }
        finally
        {
            frame.Dispose();
        }
    }

    private async Task<ReceivedResponse> SendFrameAndAwaitAsync(
        int messageId,
        PendingReceivedResponse pending,
        PooledBufferWriter frame,
        string service,
        string method,
        RpcOutboundStreamSet outboundStreams,
        CancellationToken ct)
    {
        var consumed = false;
        var requestSent = false;
        try
        {
            var deadline = GetRequestDeadline();
            var written = await AwaitRequestWriteAsync(SendOwnedFrameAsync(frame, ct), pending, deadline, ct)
                .ConfigureAwait(false);
            ThrowIfCanceledWithoutWrite(written, pending, ct);

            // Written, or timed out while still queued: either way the request may reach the remote, so a cancel follows.
            requestSent = true;
            if (written)
            {
                outboundStreams.Start();
            }

            var callerCancellation = ct.CanBeCanceled
                ? ct.Register(static state => ((IPendingResponse)state!).CancelByCaller(), pending)
                : default;
            using (callerCancellation)
            {
                _pending.StartTimeout(pending, deadline);
                try
                {
                    var received = await pending.Task.ConfigureAwait(false);
                    if (!received.Response.IsSuccess)
                    {
                        ThrowRemoteError(received);
                    }

                    received.AttachOutboundStreams(outboundStreams);
                    consumed = true;
                    return received;
                }
                catch (OperationCanceledException) when (pending.CancellationKind == PendingCancellationKind.Timeout)
                {
                    TrySendCancelForSentRequest(requestSent, messageId);
                    ct.ThrowIfCancellationRequested();
                    RpcTelemetry.RequestTimedOut();
                    throw new ServiceTimeoutException($"Request to {service}.{method} timed out.");
                }
                catch (OperationCanceledException) when (pending.CancellationKind == PendingCancellationKind.Caller)
                {
                    TrySendCancelForSentRequest(requestSent, messageId);
                    ct.ThrowIfCancellationRequested();
                    throw;
                }
            }
        }
        finally
        {
            if (!consumed)
            {
                _pending.Remove(messageId, pending, consumed: false);
            }

            ReleasePendingSlot();
            if (!consumed)
            {
                if (requestSent)
                {
                    // A running source's cancellation callback can join this invocation.
                    // Let its failure complete before waiting for source cleanup.
                    outboundStreams.DisposeInBackground();
                }
                else
                {
                    await outboundStreams.DisposeAsync().ConfigureAwait(false);
                }
            }
        }
    }

    // A response may have arrived before the write ended, but the call's uploads never started, so cancellation wins.
    private static void ThrowIfCanceledWithoutWrite(bool written, PendingReceivedResponse pending, CancellationToken ct)
    {
        if (!written && pending.CancellationKind == PendingCancellationKind.None)
        {
            ct.ThrowIfCancellationRequested();
        }
    }

    private void TrySendCancelForSentRequest(bool requestSent, int messageId)
    {
        if (requestSent)
        {
            _cancelFrames.TrySend(messageId);
        }
    }

    private static void ThrowRemoteError(ReceivedResponse received)
    {
        var error = RpcErrors.FromRemote(received.Response.ErrorMessage, received.Response.ErrorType, "Unknown error");
        received.Dispose();
        throw error;
    }
}
