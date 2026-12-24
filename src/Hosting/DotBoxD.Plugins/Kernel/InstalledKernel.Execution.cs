using DotBoxD.Hosting.Execution.Prepared;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Plugins.Runtime;
using DotBoxD.Plugins.Runtime.Lifecycle;

namespace DotBoxD.Plugins.Kernel;

public sealed partial class InstalledKernel
{
    private CompiledNoAuditRunState? _preparedValueState;
    private IDisposable? _compiledPin;

    // The host's compiled-code caches are shared and bounded. An installed kernel owns its compiled
    // executables for its lifetime instead, so other kernels' working sets cannot evict them (forcing a
    // recompile on this kernel's event path, charged to this kernel); revocation/uninstall releases them.
    private void PinCompiledExecutables()
    {
        if (_executionMode == ExecutionMode.Interpreted)
        {
            return;
        }

        _compiledPin = _host.PinCompiled(_plan);
        RegisterRevocationCallback(static kernel => Interlocked.Exchange(ref kernel._compiledPin, null)?.Dispose());
    }

    /// <summary>
    /// Compiles the kernel's runnable entrypoints during install (Compiled and Auto modes) so the cost is
    /// paid by the installer, off the event path, and no run ever waits for a compile against its wall-time
    /// budget. Compile failures are remembered and surface on the first run that needs the entrypoint.
    /// The host's execution mode always applies; the manifest's declared mode is informational only.
    /// </summary>
    internal async ValueTask PrecompileAsync(CancellationToken cancellationToken)
    {
        await _host.PrecompilePinnedAsync(_plan, _entrypoints.ShouldHandle, _executionMode, cancellationToken)
            .ConfigureAwait(false);
        if (!string.Equals(_entrypoints.Handle, _entrypoints.ShouldHandle, StringComparison.Ordinal))
        {
            await _host.PrecompilePinnedAsync(_plan, _entrypoints.Handle, _executionMode, cancellationToken)
                .ConfigureAwait(false);
        }

        if (Manifest.RpcEntrypoint is { } rpc &&
            !string.Equals(rpc, _entrypoints.ShouldHandle, StringComparison.Ordinal) &&
            !string.Equals(rpc, _entrypoints.Handle, StringComparison.Ordinal))
        {
            await _host.PrecompilePinnedAsync(_plan, rpc, _executionMode, cancellationToken).ConfigureAwait(false);
        }
    }

    internal bool HoldsCompiledPin => Volatile.Read(ref _compiledPin) is not null;

    internal bool IsCompiledPlanPinned => _host.IsCompiledPinned(_plan);

    internal long HostCompiledMaterializationCount => _host.CompiledMaterializationCount;

    // The sandbox execution scope ends before a projected payload is handed to the transport.
    internal PluginExecutionCancellation BeginCallback(string eventName, CancellationToken caller)
    {
        if (_plan.Policy.CapabilityPolicy is null)
            return PluginExecutionCancellation.Create(caller, default);

        PluginKernelRevocation.ThrowIfRevoked(IsRevoked);
        RequireActivePermissions(eventName);
        return PluginExecutionCancellation.Create(caller, RevocationToken);
    }

    // Grants and expiry are rechecked on every delivery, so a grant that expires stops later deliveries.
    private void RequireActivePermissions(string? callbackEvent = null, string? deliveredEvent = null)
    {
        if (_plan.Policy.CapabilityPolicy is not { } policy)
        {
            return;
        }

        var session = _executionOptions.CapabilitySession!;
        if (!InstalledKernelPermissions.CanExecute(policy, session, Manifest, callbackEvent))
        {
            Revoke();
            PluginKernelRevocation.ThrowIfRevoked(true);
        }

        if (deliveredEvent is not null && !InstalledKernelPermissions.CanDeliver(policy, session, Manifest, deliveredEvent))
        {
            throw new SandboxRuntimeException(new SandboxError(
                SandboxErrorCode.PermissionDenied,
                "event delivery is not declared by the kernel manifest or granted by its policy"));
        }
    }

    private async ValueTask<SandboxValue> ExecutePreparedAsync(
        string entrypoint,
        SandboxValue input,
        CancellationToken cancellationToken,
        string? deliveredEvent = null)
    {
        RequireActivePermissions(deliveredEvent: deliveredEvent);
        using var executionCancellation = PluginExecutionCancellation.Create(
            cancellationToken,
            _revocation.Token);
        var reusableNoAuditState = ReusableNoAuditState(entrypoint);
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        var result = await _host.ExecutePreparedValueInProcessAsync(
                _plan,
                entrypoint,
                input,
                _executionOptions,
                executionCancellation.Token,
                reusableNoAuditState)
            .ConfigureAwait(false);
        RecordUsage(started, result.Succeeded);
        var isRevoked = IsRevoked;
        var cancellationCallbackFailed = await RevocationCancellationCallbackFailedAsync(isRevoked).ConfigureAwait(false);
        var terminalResult = isRevoked && !cancellationCallbackFailed ? WithRevokedError(result) : result;
        RememberSuccessfulAutoCompiledRun(entrypoint, terminalResult);
        _executionObserver.Record(entrypoint, _executionMode, terminalResult);
        if (isRevoked && !cancellationCallbackFailed)
        {
            PluginKernelRevocation.ThrowIfRevoked(true);
        }

        if (!terminalResult.Succeeded)
        {
            if (terminalResult.Error?.Code == SandboxErrorCode.Cancelled &&
                (cancellationToken.IsCancellationRequested || cancellationCallbackFailed))
            {
                throw new OperationCanceledException(
                    cancellationToken.IsCancellationRequested ? cancellationToken : _revocation.Token);
            }

            throw new SandboxRuntimeException(
                terminalResult.Error ?? new SandboxError(SandboxErrorCode.HostFailure, "kernel execution failed"));
        }

        return terminalResult.Value ?? SandboxValue.Unit;
    }

    private ValueTask<bool> RevocationCancellationCallbackFailedAsync(bool isRevoked)
        => isRevoked
            ? AwaitRevocationCompletionAsync()
            : ValueTask.FromResult(false);

    private async ValueTask<bool> AwaitRevocationCompletionAsync()
    {
        try
        {
            await _revocationCancellationCallbacksCompleted.Task
                .WaitAsync(CancellationCallbackObservationTimeout)
                .ConfigureAwait(false);
            return Volatile.Read(ref _revocationCancellationCallbackFailed) != 0;
        }
        catch (TimeoutException)
        {
            // A cancellation callback can synchronously join this execution. Do not let that callback
            // indefinitely prevent the execution from observing the already-recorded revocation.
            return false;
        }
    }

    private static PreparedExecutionResult WithRevokedError(PreparedExecutionResult result)
    {
        var error = PluginKernelRevocation.Error();
        return result with
        {
            Succeeded = false,
            Value = null,
            Error = error,
            FullResult = result.FullResult is null
                ? null
                : result.FullResult with
                {
                    Succeeded = false,
                    Value = null,
                    Error = error
                }
        };
    }

    private CompiledNoAuditRunState? ReusableNoAuditState(string entrypoint)
    {
        if (_executionMode is not (ExecutionMode.Auto or ExecutionMode.Compiled) ||
            !_plan.BindingReferences.TryGetValue(entrypoint, out var bindings) ||
            bindings.Count != 0)
        {
            return null;
        }

        return _executionMode == ExecutionMode.Compiled
            ? _preparedValueState ??= new CompiledNoAuditRunState(_plan)
            : _preparedValueState;
    }

    private void RememberSuccessfulAutoCompiledRun(
        string entrypoint,
        PreparedExecutionResult result)
    {
        if (_executionMode == ExecutionMode.Auto &&
            result.Succeeded &&
            result.ActualMode == ExecutionMode.Compiled &&
            _plan.BindingReferences.TryGetValue(entrypoint, out var bindings) &&
            bindings.Count == 0)
        {
            _preparedValueState ??= new CompiledNoAuditRunState(_plan);
        }
    }
}
