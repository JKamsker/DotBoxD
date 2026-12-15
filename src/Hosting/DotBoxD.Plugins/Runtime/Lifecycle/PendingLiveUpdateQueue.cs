namespace DotBoxD.Plugins.Runtime.Lifecycle;

// Only running updates are retained. A failed update records its failure (oldest and newest unflushed
// sequence numbers) and leaves the pending set immediately, so a plugin that keeps triggering failing
// fire-and-forget updates without ever flushing cannot grow this queue.
internal sealed class PendingLiveUpdateQueue
{
    private readonly object _gate = new();
    private readonly Dictionary<long, Task> _pending = [];
    private Exception? _lastError;
    private long _errorVersion;
    private long _nextSequence;
    private (long Sequence, Exception Error)? _oldestFailure;
    private (long Sequence, Exception Error)? _newestFailure;

    public Exception? LastError
    {
        get
        {
            lock (_gate)
            {
                return _lastError;
            }
        }
    }

    internal int PendingCount
    {
        get
        {
            lock (_gate)
            {
                return _pending.Count;
            }
        }
    }

    public void Enqueue(Action update)
    {
        lock (_gate)
        {
            var sequence = ++_nextSequence;
            // The body cannot finish before it is registered: its own cleanup waits for this lock.
            _pending.Add(sequence, Task.Run(() => Run(update, sequence)));
        }
    }

    public void ClearError()
    {
        lock (_gate)
        {
            _lastError = null;
        }
    }

    public async ValueTask FlushAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Task[] pending;
        long flushedThrough;
        long errorVersion;
        lock (_gate)
        {
            pending = [.. _pending.Values];
            flushedThrough = _nextSequence;
            errorVersion = _errorVersion;
        }

        // Updates never fault their task (failures are recorded instead), so this only waits.
        await Task.WhenAll(pending).WaitAsync(cancellationToken).ConfigureAwait(false);

        Exception? failure = null;
        lock (_gate)
        {
            if (_oldestFailure is { } oldest && oldest.Sequence <= flushedThrough)
            {
                failure = oldest.Error;
                // Later enqueues were not awaited by this flush and must keep their failures.
                _oldestFailure = _newestFailure is { } newest && newest.Sequence > flushedThrough
                    ? newest
                    : null;
                _newestFailure = _oldestFailure;
                _lastError ??= failure;
            }
            else if (_errorVersion == errorVersion)
            {
                _lastError = null;
            }
        }

        if (failure is not null)
        {
            throw new InvalidOperationException("A fire-and-forget live setting update failed.", failure);
        }
    }

    private void Run(Action update, long sequence)
    {
        try
        {
            update();
            lock (_gate)
            {
                _pending.Remove(sequence);
            }
        }
        catch (Exception ex)
        {
            lock (_gate)
            {
                _pending.Remove(sequence);
                _lastError = ex;
                _errorVersion++;
                if (_oldestFailure is not { } oldest || sequence < oldest.Sequence)
                {
                    _oldestFailure = (sequence, ex);
                }

                if (_newestFailure is not { } newest || sequence > newest.Sequence)
                {
                    _newestFailure = (sequence, ex);
                }
            }
        }
    }
}
