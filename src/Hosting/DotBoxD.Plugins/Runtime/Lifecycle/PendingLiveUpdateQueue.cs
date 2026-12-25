namespace DotBoxD.Plugins.Runtime.Lifecycle;

// Only running updates are retained. A failed update records its failure (oldest and newest unflushed
// sequence numbers) and leaves the pending set immediately, so a plugin that keeps triggering failing
// fire-and-forget updates without ever flushing cannot grow this queue. An update publishes the state it reads when
// it runs, so requests for one that is still waiting to start are already covered by it: however often an update is
// enqueued, the queue holds at most its current run and one follow-up, which starts when that run ends.
internal sealed class PendingLiveUpdateQueue
{
    private readonly object _gate = new();
    private readonly Dictionary<long, Task> _pending = [];
    private readonly Dictionary<Action, ScheduledRun> _latestRuns = [];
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
            _latestRuns.TryGetValue(update, out var previous);
            if (previous is { Started: false })
            {
                return;
            }

            var run = new ScheduledRun(++_nextSequence);
            // The body cannot start before it is registered: it first waits for this lock.
            run.Task = previous is null
                ? Task.Run(() => Run(update, run))
                : previous.Task.ContinueWith(
                    _ => Run(update, run),
                    CancellationToken.None,
                    TaskContinuationOptions.DenyChildAttach,
                    TaskScheduler.Default);
            _pending.Add(run.Sequence, run.Task);
            _latestRuns[update] = run;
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

    private void Run(Action update, ScheduledRun run)
    {
        lock (_gate)
        {
            run.Started = true;
        }

        Exception? error = null;
        try
        {
            update();
        }
        catch (Exception ex)
        {
            error = ex;
        }

        lock (_gate)
        {
            _pending.Remove(run.Sequence);
            if (ReferenceEquals(_latestRuns[update], run))
            {
                _latestRuns.Remove(update);
            }

            if (error is not null)
            {
                RecordFailureUnderLock(run.Sequence, error);
            }
        }
    }

    private void RecordFailureUnderLock(long sequence, Exception error)
    {
        _lastError = error;
        _errorVersion++;
        if (_oldestFailure is not { } oldest || sequence < oldest.Sequence)
        {
            _oldestFailure = (sequence, error);
        }

        if (_newestFailure is not { } newest || sequence > newest.Sequence)
        {
            _newestFailure = (sequence, error);
        }
    }

    // Guarded by the queue's lock.
    private sealed class ScheduledRun(long sequence)
    {
        public long Sequence { get; } = sequence;
        public Task Task { get; set; } = Task.CompletedTask;
        public bool Started { get; set; }
    }
}
