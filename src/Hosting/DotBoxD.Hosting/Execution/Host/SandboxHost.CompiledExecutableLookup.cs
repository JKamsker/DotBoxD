using DotBoxD.Hosting.Execution.Compiled;
using DotBoxD.Hosting.Execution.Prepared;

namespace DotBoxD.Hosting.Execution;

public sealed partial class SandboxHost
{
    /// <summary>
    /// Keeps <paramref name="plan"/>'s compiled executables resident (outside the shared bounded caches)
    /// until the returned lease is disposed. Installed kernels hold one for their lifetime.
    /// </summary>
    internal IDisposable PinCompiled(ExecutionPlan plan)
    {
        ThrowIfDisposed();
        return _compiled.Pin(plan);
    }

    /// <summary>
    /// Compiles and materializes a pinned plan's entrypoint ahead of its first run, so the cost lands on
    /// the caller (the install path) instead of an event publisher. Failures are remembered by the pin and
    /// surface on the run that needs the entrypoint (falling back to the interpreter where allowed).
    /// </summary>
    internal async ValueTask PrecompilePinnedAsync(
        ExecutionPlan plan,
        string entrypoint,
        ExecutionMode mode,
        CancellationToken cancellationToken)
    {
        if (mode == ExecutionMode.Interpreted ||
            !_compiled.IsAvailable ||
            !_compiled.IsPinned(plan) ||
            !CompiledEntrypointSupport.CanCompile(plan, entrypoint) ||
            (mode == ExecutionMode.Auto && EntrypointHasAsyncBinding(plan, entrypoint)))
        {
            return;
        }

        try
        {
            _ = await _compiled.GetAsync(plan, entrypoint, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Remembered by the pin; the run that needs this entrypoint reports or falls back.
        }
    }

    internal long CompiledMaterializationCount => _compiled.MaterializationCount;

    internal bool IsCompiledPinned(ExecutionPlan plan) => _compiled.IsPinned(plan);

    private ValueTask<CompiledExecutable> GetCompiledExecutableAsync(
        ExecutionPlan plan,
        string entrypoint,
        SandboxExecutionOptions options,
        CancellationToken cancellationToken,
        CompiledNoAuditRunState? suppliedState)
    {
        var canUseCompletedExecutable = CanUseCompletedNoAuditExecutable(
            plan,
            entrypoint,
            options,
            cancellationToken,
            suppliedState);
        if (!canUseCompletedExecutable)
        {
            return _compiled.GetAsync(plan, entrypoint, cancellationToken);
        }

        return GetCompletedNoAuditExecutableAsync(plan, entrypoint, cancellationToken);
    }

    private ValueTask<CompiledExecutable> GetCompletedNoAuditExecutableAsync(
        ExecutionPlan plan,
        string entrypoint,
        CancellationToken cancellationToken)
    {
        if (_compiled.TryGetCompletedExecutable(plan, entrypoint, out var executable) &&
            executable.Artifact.CacheInvalidReason is null)
        {
            return ValueTask.FromResult(executable);
        }

        if (!_compiled.CanPublishCompletedExecutable)
        {
            if (_compiled.TryGetCachedCompletedExecutable(plan, entrypoint, out executable) &&
                executable.Artifact.CacheInvalidReason is null)
            {
                return ValueTask.FromResult(executable);
            }

            return _compiled.GetAsync(plan, entrypoint, cancellationToken);
        }

        return _compiled.GetAndPublishCompletedExecutableAsync(
            plan,
            entrypoint,
            cancellationToken);
    }

    private static bool CanUseCompletedNoAuditExecutable(
        ExecutionPlan plan,
        string entrypoint,
        SandboxExecutionOptions options,
        CancellationToken cancellationToken,
        CompiledNoAuditRunState? suppliedState)
    {
        if (suppliedState is not null ||
            cancellationToken.CanBeCanceled ||
            options.EnableDebugTrace ||
            options.Isolation != SandboxIsolation.InProcess ||
            !options.SuppressSuccessfulRunSummaryAudit)
        {
            return false;
        }

        return !ShouldUseCompiledAsyncWorker(plan, entrypoint) &&
               plan.BindingReferences.TryGetValue(entrypoint, out var allowedBindings) &&
               allowedBindings.Count == 0;
    }
}
