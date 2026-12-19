namespace DotBoxD.Hosting.Execution.Compiled;

// The shared execution caches are bounded LRUs, so a host with more hot entrypoints than their
// capacity would otherwise recompile and rematerialize on every run, and one tenant's working set
// could evict another tenant's executables. A pinned plan owns its compiled executables outside those
// LRUs for as long as at least one lease is held: they are compiled once, never evicted, and released
// (their load contexts unloaded) when the last lease is disposed. Compile and verification failures
// are remembered per pinned entrypoint, so a plan that cannot compile is not recompiled every run.
// Memory stays bounded by what is pinned, which is what the host has installed.
internal sealed class CompiledPlanPins : IDisposable
{
    private readonly Dictionary<ExecutionPlan, PinnedPlan> _plans = new(ReferenceEqualityComparer.Instance);
    private readonly object _gate = new();
    private int _count;
    private bool _disposed;

    public CompiledPlanPinLease Pin(ExecutionPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (!_plans.TryGetValue(plan, out var pinned))
            {
                pinned = new PinnedPlan();
                _plans.Add(plan, pinned);
                Volatile.Write(ref _count, _plans.Count);
            }

            pinned.References++;
            return new CompiledPlanPinLease(this, plan, pinned);
        }
    }

    public bool TryGetAsync(
        ExecutionPlan plan,
        string entrypoint,
        Func<ExecutionPlan, string, Task<PinnedExecutable>> compile,
        CancellationToken cancellationToken,
        out ValueTask<CompiledExecutable> executable)
    {
        // Hosts without installed kernels never pin, so their compiled lookups skip the monitor.
        if (Volatile.Read(ref _count) == 0)
        {
            executable = default;
            return false;
        }

        Lazy<Task<PinnedExecutable>> work;
        bool created;
        lock (_gate)
        {
            if (_disposed || !_plans.TryGetValue(plan, out var pinned))
            {
                executable = default;
                return false;
            }

            created = !pinned.Executables.TryGetValue(entrypoint, out work!);
            if (created)
            {
                work = CreateWork(plan, entrypoint, compile);
                pinned.Executables.Add(entrypoint, work);
            }
        }

        executable = work.IsValueCreated && work.Value.IsCompletedSuccessfully
            ? ValueTask.FromResult(work.Value.Result.Executable with { MaterializationStatus = "Hit" })
            : AwaitAsync(work, created, cancellationToken);
        return true;
    }

    public void Dispose()
    {
        PinnedPlan[] released;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            released = [.. _plans.Values];
            _plans.Clear();
            Volatile.Write(ref _count, 0);
        }

        foreach (var pinned in released)
        {
            pinned.ReleaseExecutables();
        }
    }

    internal bool IsPinned(ExecutionPlan plan)
    {
        lock (_gate)
        {
            return _plans.ContainsKey(plan);
        }
    }

    internal void Release(ExecutionPlan plan, PinnedPlan pinned)
    {
        lock (_gate)
        {
            if (--pinned.References > 0 ||
                !_plans.TryGetValue(plan, out var current) ||
                !ReferenceEquals(current, pinned))
            {
                return;
            }

            _plans.Remove(plan);
            Volatile.Write(ref _count, _plans.Count);
        }

        pinned.ReleaseExecutables();
    }

    // Kept out of TryGetAsync: a lambda there would allocate its closure on every lookup, pinned or not.
    private static Lazy<Task<PinnedExecutable>> CreateWork(
        ExecutionPlan plan,
        string entrypoint,
        Func<ExecutionPlan, string, Task<PinnedExecutable>> compile)
        => new(() => compile(plan, entrypoint), LazyThreadSafetyMode.ExecutionAndPublication);

    private static async ValueTask<CompiledExecutable> AwaitAsync(
        Lazy<Task<PinnedExecutable>> work,
        bool created,
        CancellationToken cancellationToken)
    {
        try
        {
            var pinned = await work.Value.WaitAsync(cancellationToken).ConfigureAwait(false);
            return created ? pinned.Executable : pinned.Executable with { MaterializationStatus = "Hit" };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            CompiledWorkFailureObserver.Observe(work);
            throw;
        }
    }

    internal sealed class PinnedPlan
    {
        public int References { get; set; }

        public Dictionary<string, Lazy<Task<PinnedExecutable>>> Executables { get; } = new(StringComparer.Ordinal);

        public void ReleaseExecutables()
        {
            // Called only after the plan left the registry, so no lookup can add an entrypoint now.
            foreach (var work in Executables.Values)
            {
                DisposeWhenMaterialized(work);
            }

            Executables.Clear();
        }

        private static void DisposeWhenMaterialized(Lazy<Task<PinnedExecutable>> work)
        {
            if (!work.IsValueCreated)
            {
                return;
            }

            var task = work.Value;
            if (task.IsCompletedSuccessfully)
            {
                task.Result.Materialized.Dispose();
                return;
            }

            // A compile still in flight owns its load context once it finishes; unload it then.
            _ = task.ContinueWith(
                static completed =>
                {
                    if (completed.Status == TaskStatus.RanToCompletion)
                    {
                        completed.Result.Materialized.Dispose();
                    }
                    else
                    {
                        _ = completed.Exception;
                    }
                },
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        }
    }
}

internal sealed record PinnedExecutable(MaterializedCompiledArtifact Materialized, CompiledExecutable Executable);

/// <summary>Keeps a plan's compiled executables resident until disposed; disposal is idempotent.</summary>
internal sealed class CompiledPlanPinLease : IDisposable
{
    private CompiledPlanPins? _owner;
    private readonly ExecutionPlan _plan;
    private readonly CompiledPlanPins.PinnedPlan _pinned;

    internal CompiledPlanPinLease(CompiledPlanPins owner, ExecutionPlan plan, CompiledPlanPins.PinnedPlan pinned)
    {
        _owner = owner;
        _plan = plan;
        _pinned = pinned;
    }

    public void Dispose() => Interlocked.Exchange(ref _owner, null)?.Release(_plan, _pinned);
}
