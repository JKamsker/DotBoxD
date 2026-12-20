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
    /// Awaits a request write, but not past <paramref name="deadline"/>. False when the deadline passed first and
    /// <paramref name="pending"/> was timed out, so awaiting it reports the timeout. The write is not interrupted (a frame
    /// cut off midway would corrupt the connection): it goes on in the background, and the caller's timeout path queues a
    /// cancel frame behind it in case it is written after all.
    /// </summary>
    internal ValueTask<bool> AwaitRequestWriteAsync(ValueTask write, IPendingResponse pending, long deadline)
    {
        if (write.IsCompletedSuccessfully)
        {
            write.GetAwaiter().GetResult();
            return new ValueTask<bool>(true);
        }

        return AwaitRequestWriteCoreAsync(write.AsTask(), pending, deadline, frame: null);
    }

    /// <summary>
    /// As <see cref="AwaitRequestWriteAsync(ValueTask, IPendingResponse, long)"/> for a write that reads from
    /// <paramref name="frame"/>; the frame is released once the write ends, even when the call stopped waiting for it.
    /// </summary>
    internal ValueTask<bool> AwaitRequestWriteAsync(
        Task write,
        IPendingResponse pending,
        long deadline,
        PooledBufferWriter frame) =>
        AwaitRequestWriteCoreAsync(write, pending, deadline, frame);

    private async ValueTask<bool> AwaitRequestWriteCoreAsync(
        Task write,
        IPendingResponse pending,
        long deadline,
        PooledBufferWriter? frame)
    {
        if (deadline != long.MaxValue && !write.IsCompleted)
        {
            using var expiry = new CancellationTokenSource();
            var expired = Task.Delay(RemainingMilliseconds(deadline), expiry.Token);
            if (await Task.WhenAny(write, expired).ConfigureAwait(false) != write &&
                _pending.TryCancel(pending.MessageId, pending, PendingCancellationKind.Timeout))
            {
                ReleaseWhenWritten(write, frame);
                return false;
            }

            expiry.Cancel();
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

    private static int RemainingMilliseconds(long deadline)
    {
        var remaining = Math.Ceiling((deadline - Stopwatch.GetTimestamp()) * 1000.0 / Stopwatch.Frequency);
        return (int)Math.Min(int.MaxValue, Math.Max(0, remaining));
    }

    private static void ReleaseWhenWritten(Task write, PooledBufferWriter? frame) =>
        _ = write.ContinueWith(
            static (completed, state) =>
            {
                ((PooledBufferWriter?)state)?.Dispose();
                // The caller already reported the timeout; a write failing later only means the connection went away.
                _ = completed.Exception;
            },
            frame,
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
}
