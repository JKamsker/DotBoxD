using DotBoxD.Hosting.Execution.Prepared;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Plugins.Runtime;
using DotBoxD.Plugins.Runtime.Lifecycle;

namespace DotBoxD.Plugins.Kernel;

public sealed partial class InstalledKernel
{
    private CompiledNoAuditRunState? _preparedValueState;

    // The sandbox execution scope ends before a projected payload is handed to the transport.
    internal PluginExecutionCancellation BeginCallback(string eventName, CancellationToken caller)
    {
        if (_plan.Policy.CapabilityPolicy is null)
            return PluginExecutionCancellation.Create(caller, default);

        PluginKernelRevocation.ThrowIfRevoked(IsRevoked);
        RequireActivePermissions(eventName);
        return PluginExecutionCancellation.Create(caller, RevocationToken);
    }

    private void RequireActivePermissions(string? callbackEvent = null)
    {
        if (_plan.Policy.CapabilityPolicy is { } policy &&
            !InstalledKernelPermissions.CanExecute(policy, _executionOptions.CapabilitySession!, Manifest, callbackEvent))
        {
            Revoke();
            PluginKernelRevocation.ThrowIfRevoked(true);
        }
    }

    private async ValueTask<SandboxValue> ExecutePreparedAsync(
        string entrypoint,
        SandboxValue input,
        CancellationToken cancellationToken)
    {
        RequireActivePermissions();
        using var executionCancellation = PluginExecutionCancellation.Create(
            cancellationToken,
            _revocation.Token);
        var reusableNoAuditState = ReusableNoAuditState(entrypoint);
        var result = await _host.ExecutePreparedValueInProcessAsync(
                _plan,
                entrypoint,
                input,
                _executionOptions,
                executionCancellation.Token,
                reusableNoAuditState)
            .ConfigureAwait(false);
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
