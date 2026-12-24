namespace DotBoxD.Kernels;

/// <summary>
/// Whether a compiled entrypoint's async host bindings have recently made a run wait. A run that never waits does
/// not need the dedicated worker thread that protects the thread pool from a blocked pump, so the host can run it
/// on the caller instead and skip two cross-thread hand-offs. The first runs go to the worker; once
/// <see cref="InitialSynchronousRuns"/> of them in a row completed every binding synchronously, runs move inline.
/// A run that waits (inline or not) moves the entrypoint back to the worker and doubles the number of synchronous
/// worker runs required before trying inline again (up to <see cref="MaxSynchronousRunsBeforeRetry"/>), so an
/// entrypoint whose bindings really are asynchronous blocks a caller thread at most once per retry window, per
/// concurrently running caller.
/// </summary>
internal sealed class AsyncBindingCompletionHistory
{
    internal const int InitialSynchronousRuns = 8;
    internal const int MaxSynchronousRunsBeforeRetry = 1 << 16;

    private int _requiredSynchronousRuns = InitialSynchronousRuns;
    private int _synchronousRuns;
    private volatile bool _runInline;

    public bool PrefersInline => _runInline;

    public void Record(bool waited)
    {
        if (waited)
        {
            RecordWait();
            return;
        }

        if (_runInline)
        {
            return;
        }

        // Racy counting is fine: concurrent runs can only shift the switch by a few runs.
        var synchronousRuns = _synchronousRuns + 1;
        _synchronousRuns = synchronousRuns;
        if (synchronousRuns >= Volatile.Read(ref _requiredSynchronousRuns))
        {
            _runInline = true;
        }
    }

    private void RecordWait()
    {
        var wasInline = _runInline;
        _runInline = false;
        _synchronousRuns = 0;
        if (wasInline)
        {
            var required = Volatile.Read(ref _requiredSynchronousRuns);
            Volatile.Write(ref _requiredSynchronousRuns, Math.Min(MaxSynchronousRunsBeforeRetry, required * 2));
        }
    }
}
