using DotBoxD.Services.Buffers;
using DotBoxD.Services.Exceptions;

namespace DotBoxD.Services.Client;

internal static class PooledUnaryPendingSend
{
    public static async ValueTask<TResponse> AwaitFrameAsync<TResponse>(
        RpcPeerOutboundInvoker owner,
        int messageId,
        PendingValueTaskUnaryResponse<TResponse> pending,
        ValueTask sendTask,
        CancellationToken callerToken)
    {
        var callerCancellation = default(CancellationTokenRegistration);
        var pendingConsumed = false;
        try
        {
            // False when the deadline passed first; the pending then reports the timeout below.
            var deadline = owner.GetRequestDeadline();
            _ = await owner.AwaitRequestWriteAsync(sendTask, pending, deadline, callerToken).ConfigureAwait(false);
            callerCancellation = pending.RegisterCallerCancellation(callerToken);
            owner.StartPooledTimeoutIfNeeded(pending, deadline);
            try
            {
                return await pending.ValueTask.ConfigureAwait(false);
            }
            catch (ServiceTimeoutException) when (
                pending.CancellationKind == PendingCancellationKind.Timeout)
            {
                owner.TrySendPooledCancel(messageId);
                callerToken.ThrowIfCancellationRequested();
                throw;
            }
            catch (OperationCanceledException) when (
                pending.CancellationKind == PendingCancellationKind.Caller)
            {
                owner.TrySendPooledCancel(messageId);
                callerToken.ThrowIfCancellationRequested();
                throw;
            }
            finally
            {
                pendingConsumed = true;
            }
        }
        finally
        {
            Complete(owner, pending, pendingConsumed, callerCancellation);
        }
    }

    public static async ValueTask<TResponse> AwaitMemoryAsync<TResponse>(
        RpcPeerOutboundInvoker owner,
        int messageId,
        PendingValueTaskUnaryResponse<TResponse> pending,
        PooledBufferWriter frame,
        Task sendTask,
        CancellationToken callerToken)
    {
        var callerCancellation = default(CancellationTokenRegistration);
        var pendingConsumed = false;
        try
        {
            // Releases the frame once the write ends; false when the deadline passed first.
            var deadline = owner.GetRequestDeadline();
            _ = await owner.AwaitRequestWriteAsync(sendTask, pending, deadline, frame, callerToken).ConfigureAwait(false);
            callerCancellation = pending.RegisterCallerCancellation(callerToken);
            owner.StartPooledTimeoutIfNeeded(pending, deadline);
            try
            {
                return await pending.ValueTask.ConfigureAwait(false);
            }
            catch (ServiceTimeoutException) when (
                pending.CancellationKind == PendingCancellationKind.Timeout)
            {
                owner.TrySendPooledCancel(messageId);
                callerToken.ThrowIfCancellationRequested();
                throw;
            }
            catch (OperationCanceledException) when (
                pending.CancellationKind == PendingCancellationKind.Caller)
            {
                owner.TrySendPooledCancel(messageId);
                callerToken.ThrowIfCancellationRequested();
                throw;
            }
            finally
            {
                pendingConsumed = true;
            }
        }
        finally
        {
            Complete(owner, pending, pendingConsumed, callerCancellation);
        }
    }

    private static void Complete(
        RpcPeerOutboundInvoker owner,
        PooledPendingResponse pending,
        bool pendingConsumed,
        CancellationTokenRegistration callerCancellation)
    {
        try
        {
            callerCancellation.Dispose();
        }
        finally
        {
            owner.CompletePooledWrapper(pending, pendingConsumed);
        }
    }
}
