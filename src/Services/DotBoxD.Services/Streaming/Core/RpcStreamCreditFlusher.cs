namespace DotBoxD.Services.Streaming.Core;

/// <summary>
/// Coalesces a receiver's returned credit into as few StreamCredit frames as possible: one flush loop runs at a
/// time and sends everything added while it was busy.
/// </summary>
internal sealed class RpcStreamCreditFlusher(RpcStreamReceiver receiver)
{
    private int _flushScheduled;
    private int _pendingCount;

    public void Add(int count)
    {
        AddPending(count);
        if (Interlocked.Exchange(ref _flushScheduled, 1) == 0)
        {
            _ = FlushBestEffortAsync();
        }
    }

    private void AddPending(int count)
    {
        while (true)
        {
            var current = Volatile.Read(ref _pendingCount);
            var next = current > int.MaxValue - count ? int.MaxValue : current + count;
            if (Interlocked.CompareExchange(ref _pendingCount, next, current) == current)
            {
                return;
            }
        }
    }

    private async Task FlushBestEffortAsync()
    {
        while (true)
        {
            var count = Interlocked.Exchange(ref _pendingCount, 0);
            if (count > 0)
            {
                if (receiver.IsCompleted)
                {
                    return;
                }

                await receiver.SendCreditBestEffortAsync(count, CancellationToken.None).ConfigureAwait(false);
            }

            if (Volatile.Read(ref _pendingCount) != 0)
            {
                continue;
            }

            Interlocked.Exchange(ref _flushScheduled, 0);
            if (Volatile.Read(ref _pendingCount) == 0 ||
                Interlocked.Exchange(ref _flushScheduled, 1) != 0)
            {
                return;
            }
        }
    }
}
