using System.Diagnostics;
using DotBoxD.Services.Buffers;

namespace DotBoxD.Services.Client;

/// <summary>
/// <see cref="Peer.RpcPeerOptions.RequestTimeout"/> covers the whole call: the wait to write the request as well as the
/// wait for its response. A write that does not complete synchronously (queued behind other sends, or blocked by a remote
/// that stopped reading) runs against the call's deadline, and the response wait gets only what is left of it.
/// </summary>
internal sealed partial class RpcPeerOutboundInvoker
{
    /// <summary>The deadline of a call whose request write is about to be awaited; <see cref="long.MaxValue"/> for none.</summary>
    internal long GetRequestDeadline() =>
        _hasFiniteTimeout ? PendingRequestTimeoutScheduler.GetDeadline(_timeout) : long.MaxValue;

    /// <summary>
    /// Awaits a request write, but not past <paramref name="deadline"/>, the caller's cancellation or the end of the
    /// connection, none of which interrupts a write in progress (a frame cut off midway would corrupt the connection).
    /// False when the deadline or the connection's end came first; <paramref name="pending"/> then has its outcome, so
    /// awaiting it reports the timeout or the connection error, and the caller's timeout path queues a cancel frame.
    /// Caller cancellation throws, and a cancel frame follows only if the request is written after all. False when a
    /// response arrived first: <paramref name="pending"/> then has the response.
    /// </summary>
    internal ValueTask<bool> AwaitRequestWriteAsync(
        ValueTask write,
        IPendingResponse pending,
        long deadline,
        CancellationToken callerToken)
    {
        if (write.IsCompletedSuccessfully)
        {
            write.GetAwaiter().GetResult();
            return new ValueTask<bool>(true);
        }

        return AwaitRequestWriteCoreAsync(write.AsTask(), pending, deadline, frame: null, callerToken);
    }

    /// <summary>
    /// As <see cref="AwaitRequestWriteAsync(ValueTask, IPendingResponse, long, CancellationToken)"/> for a write that
    /// reads from <paramref name="frame"/>; the frame is released once the write ends, even when the call stopped
    /// waiting for it.
    /// </summary>
    internal ValueTask<bool> AwaitRequestWriteAsync(
        Task write,
        IPendingResponse pending,
        long deadline,
        PooledBufferWriter frame,
        CancellationToken callerToken) =>
        AwaitRequestWriteCoreAsync(write, pending, deadline, frame, callerToken);

    private async ValueTask<bool> AwaitRequestWriteCoreAsync(
        Task write,
        IPendingResponse pending,
        long deadline,
        PooledBufferWriter? frame,
        CancellationToken callerToken)
    {
        if (!write.IsCompleted)
        {
            var messageId = pending.MessageId;
            var end = await WaitForRequestWriteAsync(write, pending, deadline, callerToken).ConfigureAwait(false);
            if (end != RequestWriteEnd.Written)
            {
                ReleaseWhenWritten(write, frame);
                if (end == RequestWriteEnd.CallerCanceled &&
                    _pending.TryCancel(messageId, pending, PendingCancellationKind.Caller))
                {
                    SendCancelWhenWritten(write, messageId);
                    throw new OperationCanceledException(callerToken);
                }

                return false;
            }
        }

        try
        {
            await write.ConfigureAwait(false);
        }
        finally
        {
            frame?.Dispose();
        }

        return true;
    }

    private async Task<RequestWriteEnd> WaitForRequestWriteAsync(
        Task write,
        IPendingResponse pending,
        long deadline,
        CancellationToken callerToken)
    {
        var ended = _connectionEnded.Task;
        if (deadline == long.MaxValue && !callerToken.CanBeCanceled)
        {
            return GetWriteEnd(write, await Task.WhenAny(write, ended).ConfigureAwait(false), callerToken);
        }

        using var waiting = CancellationTokenSource.CreateLinkedTokenSource(callerToken);
        var givenUp = Task.Delay(RemainingMilliseconds(deadline), waiting.Token);
        var first = await Task.WhenAny(write, ended, givenUp).ConfigureAwait(false);
        if (first == givenUp &&
            !callerToken.IsCancellationRequested &&
            !_pending.TryCancel(pending.MessageId, pending, PendingCancellationKind.Timeout))
        {
            // The response arrived before the write reported its end. The call succeeded, so its uploads still start.
            givenUp = Task.Delay(Timeout.Infinite, waiting.Token);
            first = await Task.WhenAny(write, ended, givenUp).ConfigureAwait(false);
        }

        waiting.Cancel();
        return GetWriteEnd(write, first, callerToken);
    }

    private RequestWriteEnd GetWriteEnd(Task write, Task first, CancellationToken callerToken)
    {
        if (first == write)
        {
            return FailedAsConnectionEnded(write) ? RequestWriteEnd.Abandoned : RequestWriteEnd.Written;
        }

        if (first == _connectionEnded.Task || !callerToken.IsCancellationRequested)
        {
            return RequestWriteEnd.Abandoned;
        }

        return write.IsCompletedSuccessfully ? RequestWriteEnd.Written : RequestWriteEnd.CallerCanceled;
    }

    // Closing the channel fails the write as well; the pending response already holds the connection error to report.
    private bool FailedAsConnectionEnded(Task write) => write.IsFaulted && _connectionEnded.Task.IsCompleted;

    private void SendCancelWhenWritten(Task write, int messageId) =>
        _ = write.ContinueWith(
            _ => _cancelFrames.TrySend(messageId),
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously | TaskContinuationOptions.OnlyOnRanToCompletion,
            TaskScheduler.Default);

    private enum RequestWriteEnd
    {
        Written,
        Abandoned,
        CallerCanceled,
    }

    private static int RemainingMilliseconds(long deadline)
    {
        if (deadline == long.MaxValue)
        {
            return Timeout.Infinite;
        }

        var remaining = Math.Ceiling((deadline - Stopwatch.GetTimestamp()) * 1000.0 / Stopwatch.Frequency);
        return (int)Math.Min(int.MaxValue, Math.Max(0, remaining));
    }

    private static void ReleaseWhenWritten(Task write, PooledBufferWriter? frame) =>
        _ = write.ContinueWith(
            static (completed, state) =>
            {
                ((PooledBufferWriter?)state)?.Dispose();
                // The caller already reported its outcome; a write failing later only means the connection went away.
                _ = completed.Exception;
            },
            frame,
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
}
