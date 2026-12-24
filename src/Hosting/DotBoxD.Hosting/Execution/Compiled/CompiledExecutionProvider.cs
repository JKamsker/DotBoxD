using System.Runtime.CompilerServices;
using DotBoxD.Kernels.Compiler;
using DotBoxD.Kernels.Compiler.Emitters;

namespace DotBoxD.Hosting.Execution.Compiled;

internal sealed class CompiledExecutionProvider : IDisposable
{
    private ISandboxCompiler? _compiler;
    private readonly CompiledArtifactExecutionCache _artifacts = new();
    private readonly CompiledExecutableExecutionCache _executables = new();
    private readonly CompiledExecutableCache _materialized;
    private readonly CompiledPlanPins _pins = new();
    private readonly Func<ExecutionPlan, string, Task<PinnedExecutable>> _compilePinned;
    private long _materializationCount;

    public CompiledExecutionProvider(ISandboxCompiler? compiler)
    {
        _compiler = compiler;
        _materialized = new CompiledExecutableCache(MaterializeAsync);
        _compilePinned = CompilePinnedAsync;
    }

    // Counts verified load-context materializations so tests can prove executables are not rebuilt.
    internal long MaterializationCount => Interlocked.Read(ref _materializationCount);

    internal CompiledPlanPinLease Pin(ExecutionPlan plan)
    {
        _materialized.ThrowIfDisposed();
        return _pins.Pin(plan);
    }

    internal bool IsPinned(ExecutionPlan plan) => _pins.IsPinned(plan);

    public bool IsAvailable
    {
        get
        {
            var compiler = Volatile.Read(ref _compiler);
            return compiler is not null &&
                (compiler is not ReflectionEmitSandboxCompiler || RuntimeFeature.IsDynamicCodeSupported);
        }
    }

    public ValueTask<CompiledExecutable> GetAsync(
        ExecutionPlan plan,
        string entrypoint,
        CancellationToken cancellationToken)
    {
        var compiler = ReadCompiler();
        if (TryGetPinned(plan, entrypoint, cancellationToken, out var pinned))
        {
            return pinned;
        }

        return compiler is ReflectionEmitSandboxCompiler { UsesPersistentCache: false }
            ? GetCachedReflectionExecutableAsync(plan, entrypoint, cancellationToken)
            : GetCompilerExecutableAsync(plan, entrypoint, cancellationToken);
    }

    internal ValueTask<CompiledExecutable> GetAndPublishCompletedExecutableAsync(
        ExecutionPlan plan,
        string entrypoint,
        CancellationToken cancellationToken)
    {
        var compiler = ReadCompiler();
        if (TryGetPinned(plan, entrypoint, cancellationToken, out var pinned))
        {
            return pinned;
        }

        if (compiler is not
            ReflectionEmitSandboxCompiler { UsesPersistentCache: false } reflectionCompiler)
        {
            return GetCompilerExecutableAsync(plan, entrypoint, cancellationToken);
        }

        var hotState = _executables.GetOrCreateHotEntry();
        return GetAndPublishCachedReflectionExecutableAsync(
            hotState,
            reflectionCompiler,
            plan,
            entrypoint,
            cancellationToken);
    }

    public bool TryGetCompletedExecutable(
        ExecutionPlan plan,
        string entrypoint,
        out CompiledExecutable executable)
    {
        if (Volatile.Read(ref _compiler) is not ReflectionEmitSandboxCompiler { UsesPersistentCache: false })
        {
            executable = default;
            return false;
        }

        return _executables.TryGetHot(plan, entrypoint, out executable);
    }

    public bool TryGetCachedCompletedExecutable(
        ExecutionPlan plan,
        string entrypoint,
        out CompiledExecutable executable)
    {
        if (Volatile.Read(ref _compiler) is not ReflectionEmitSandboxCompiler { UsesPersistentCache: false } ||
            _executables.HasHotCapacity)
        {
            executable = default;
            return false;
        }

        return _executables.TryGetCompletedExactWithoutTouch(plan, entrypoint, out executable);
    }

    public void Dispose()
    {
        // Close materialization admission before invalidating executable entries so a racing
        // lookup cannot publish a newly materialized delegate after cache teardown.
        if (!_materialized.TryBeginDispose())
        {
            return;
        }

        var compiler = Interlocked.Exchange(ref _compiler, null);
        try
        {
            _pins.Dispose();
            _artifacts.Dispose();
            if (compiler is ReflectionEmitSandboxCompiler { UsesPersistentCache: false })
            {
                _executables.Dispose();
            }
        }
        finally
        {
            _materialized.CompleteDispose();
        }
    }

    internal bool HasHotExecutableFor(ExecutionPlan plan, string entrypoint)
        => _executables.HasHot(plan, entrypoint);

    internal bool CanPublishCompletedExecutable
        => Volatile.Read(ref _compiler) is ReflectionEmitSandboxCompiler { UsesPersistentCache: false } &&
           _executables.HasHotCapacity;

    private ISandboxCompiler? ReadCompiler()
    {
        // Snapshot before checking disposal so an admitted invocation cannot read a cleared field.
        var compiler = Volatile.Read(ref _compiler);
        _materialized.ThrowIfDisposed();
        return compiler;
    }

    private bool TryGetPinned(
        ExecutionPlan plan,
        string entrypoint,
        CancellationToken cancellationToken,
        out ValueTask<CompiledExecutable> executable)
        => _pins.TryGetAsync(plan, entrypoint, _compilePinned, cancellationToken, out executable);

    // Pinned executables bypass the shared LRUs entirely and own their load context, so an LRU
    // eviction can neither unload them nor force their plan to recompile.
    private async Task<PinnedExecutable> CompilePinnedAsync(ExecutionPlan plan, string entrypoint)
    {
        var compiler = ReadCompiler();
        var artifact = await compiler!.CompileAsync(plan, new CompileOptions(entrypoint), CancellationToken.None)
            .ConfigureAwait(false);
        var materialized = await MaterializeAsync(artifact, plan, entrypoint, CancellationToken.None)
            .ConfigureAwait(false);
        var loaded = materialized.Artifact;
        if (loaded.CacheStatus != artifact.CacheStatus ||
            !string.Equals(loaded.CacheInvalidReason, artifact.CacheInvalidReason, StringComparison.Ordinal))
        {
            loaded = loaded with
            {
                CacheStatus = artifact.CacheStatus,
                CacheInvalidReason = artifact.CacheInvalidReason
            };
        }

        return new PinnedExecutable(
            materialized,
            new CompiledExecutable(loaded, "Miss", materialized.SupportsReturnValidationProof));
    }

    private ValueTask<MaterializedCompiledArtifact> MaterializeAsync(
        CompiledArtifact artifact,
        ExecutionPlan plan,
        string entrypoint,
        CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _materializationCount);
        return CompiledArtifactGuard.MaterializeExecutableAsync(artifact, plan, entrypoint, cancellationToken);
    }

    private async ValueTask<CompiledExecutable> GetCompilerExecutableAsync(
        ExecutionPlan plan,
        string entrypoint,
        CancellationToken cancellationToken)
    {
        var compiler = ReadCompiler();
        var artifact = await compiler!.CompileAsync(plan, new CompileOptions(entrypoint), cancellationToken)
            .ConfigureAwait(false);
        return await _materialized.GetAsync(artifact, plan, entrypoint, cancellationToken)
            .ConfigureAwait(false);
    }

    private async ValueTask<CompiledExecutable> GetCachedReflectionExecutableAsync(
        ExecutionPlan plan,
        string entrypoint,
        CancellationToken cancellationToken)
    {
        var compiler = ReadCompiler();
        var artifact = await _artifacts.GetAsync(
                plan,
                entrypoint,
                compiler!,
                cancellationToken)
            .ConfigureAwait(false);
        return await _executables.GetAsync(
                plan,
                entrypoint,
                _materialized,
                artifact,
                cancellationToken)
            .ConfigureAwait(false);
    }

    private async ValueTask<CompiledExecutable> GetAndPublishCachedReflectionExecutableAsync(
        CompiledExecutableHotEntry hotState,
        ReflectionEmitSandboxCompiler compiler,
        ExecutionPlan plan,
        string entrypoint,
        CancellationToken cancellationToken)
    {
        var artifact = await _artifacts.GetAsync(
                plan,
                entrypoint,
                compiler,
                cancellationToken)
            .ConfigureAwait(false);
        var executable = await _executables.GetAsync(
                plan,
                entrypoint,
                _materialized,
                artifact,
                cancellationToken)
            .ConfigureAwait(false);
        _executables.TryPublishMostRecentCompletedExact(plan, entrypoint, hotState);

        return executable;
    }
}
