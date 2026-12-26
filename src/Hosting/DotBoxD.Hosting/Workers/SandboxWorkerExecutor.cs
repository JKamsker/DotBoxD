using System.Runtime.CompilerServices;
using DotBoxD.Hosting.Execution;
using DotBoxD.Kernels.Sandbox;

namespace DotBoxD.Hosting;

using DotBoxD.Kernels;

internal sealed class SandboxWorkerExecutor(ConfiguredSandboxWorker? worker) : IDisposable
{
    // A worker always needs a full run summary for result validation. Cache this immutable copy
    // by reference so repeated executions keep the exact host session without allocating per call.
    private static readonly ConditionalWeakTable<SandboxExecutionOptions, SandboxExecutionOptions> WorkerOptions = new();
    private ConfiguredSandboxWorker? _worker = worker;

    public ValueTask<SandboxExecutionResult> ExecuteAsync(
        ExecutionPlan plan,
        string entrypoint,
        SandboxValue input,
        SandboxExecutionOptions options,
        CancellationToken cancellationToken)
        => ExecuteCoreAsync(Volatile.Read(ref _worker), plan, entrypoint, input, options, cancellationToken);

    public void Dispose()
        => Volatile.Write(ref _worker, null);

    // An admitted call keeps its own worker reference while awaiting its result.
    private static async ValueTask<SandboxExecutionResult> ExecuteCoreAsync(
        ConfiguredSandboxWorker? worker,
        ExecutionPlan plan,
        string entrypoint,
        SandboxValue input,
        SandboxExecutionOptions options,
        CancellationToken cancellationToken)
    {
        if (worker is null || !worker.Profile.SatisfiesWorkerProcess)
        {
            return Execution.SandboxHost.WorkerIsolationUnavailableResult(plan, options, worker?.Profile);
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return Execution.SandboxHost.WorkerIsolationFailedResult(
                plan,
                options,
                WorkerCancellationOrTimeoutError(cancellationToken));
        }

        var workerOptions = WorkerOptions.GetValue(options, static value => value with
        {
            Isolation = SandboxIsolation.InProcess,
            SuppressSuccessfulRunSummaryAudit = false
        });
        using var timeout = CreateWorkerTimeoutSource(cancellationToken, plan.Budget.EffectiveWallTime,
            options.CapabilitySession?.RevocationToken ?? default);
        var dispatchedAt = plan.Policy.BindingGrantClock;
        Task<SandboxExecutionResult>? pending = null;
        try
        {
            pending = worker.Client.ExecuteInWorkerAsync(
                    plan,
                    entrypoint,
                    input,
                    workerOptions,
                    timeout.Token)
                .AsTask();
            var result = await pending
                .WaitAsync(timeout.Token)
                .ConfigureAwait(false);
            if (timeout.IsCancellationRequested)
            {
                return Execution.SandboxHost.WorkerIsolationFailedResult(
                    plan,
                    options,
                    WorkerCancellationOrTimeoutError(cancellationToken));
            }

            return ValidateResult(plan, entrypoint, options, result, dispatchedAt, timeout.Token, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            ObserveLateFailure(pending);
            return Execution.SandboxHost.WorkerIsolationFailedResult(
                plan,
                options,
                WorkerCancellationOrTimeoutError(cancellationToken));
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            ObserveLateFailure(pending);
            return Execution.SandboxHost.WorkerIsolationFailedResult(
                plan,
                options,
                WorkerCancellationOrTimeoutError(cancellationToken));
        }
        catch (Exception) when (timeout.IsCancellationRequested)
        {
            ObserveLateFailure(pending);
            return Execution.SandboxHost.WorkerIsolationFailedResult(
                plan,
                options,
                WorkerCancellationOrTimeoutError(cancellationToken));
        }
        catch (Exception)
        {
            return Execution.SandboxHost.WorkerIsolationFailedResult(
                plan,
                options,
                new SandboxError(SandboxErrorCode.HostFailure, "worker process execution failed"));
        }
    }

    private static SandboxExecutionResult ValidateResult(
        ExecutionPlan plan,
        string entrypoint,
        SandboxExecutionOptions options,
        SandboxExecutionResult result,
        DateTimeOffset dispatchedAt,
        CancellationToken timeoutToken,
        CancellationToken callerToken)
    {
        var resultIsValid = SandboxWorkerResultValidator.Validate(
            plan,
            entrypoint,
            options,
            result,
            RunGrantWindow.Since(dispatchedAt, plan.Policy),
            out var error);
        if (timeoutToken.IsCancellationRequested)
        {
            return Execution.SandboxHost.WorkerIsolationFailedResult(
                plan,
                options,
                WorkerCancellationOrTimeoutError(callerToken));
        }

        return resultIsValid
            ? result with
            {
                AuditEvents = result.AuditEvents.ToSequencedArray(),
                ExecutionDispatched = true
            }
            : Execution.SandboxHost.WorkerIsolationFailedResult(plan, options, error);
    }

    private static void ObserveLateFailure(Task? pending)
    {
        if (pending is null)
        {
            return;
        }
        if (pending.IsCompleted)
        {
            _ = pending.Exception;
            return;
        }

        // Cancellation stops the wait, but a worker can still complete with a failure later.
        // Fault observation must not retain the canceled waiter's ambient state.
        using var flow = ExecutionContext.SuppressFlow();
        _ = pending.ContinueWith(
            static completed => { _ = completed.Exception; },
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    private static SandboxError WorkerCancellationOrTimeoutError(CancellationToken callerToken)
        => callerToken.IsCancellationRequested
            ? new SandboxError(SandboxErrorCode.Cancelled, "worker process execution was cancelled")
            : new SandboxError(SandboxErrorCode.Timeout, "worker process execution timed out");

    private static CancellationTokenSource CreateWorkerTimeoutSource(
        CancellationToken callerToken,
        TimeSpan wallTime,
        CancellationToken revocation)
    {
        var timeout = revocation.CanBeCanceled
            ? CancellationTokenSource.CreateLinkedTokenSource(callerToken, revocation)
            : callerToken.CanBeCanceled
            ? CancellationTokenSource.CreateLinkedTokenSource(callerToken)
            : new CancellationTokenSource();
        timeout.CancelAfter(wallTime);
        return timeout;
    }
}
