using DotBoxD.Hosting.Execution;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Sandbox;

namespace DotBoxD.Hosting;

using DotBoxD.Kernels;

/// <summary>
/// Advanced SPI for wiring <see cref="SandboxIsolation.WorkerProcess"/> to a real out-of-process
/// boundary. A consumer implements the transport/process lifecycle and runs the requested plan on
/// the worker side. The host re-validates the returned result envelope before publishing it, so a
/// misbehaving worker fails closed rather than escaping the sandbox contract.
/// </summary>
/// <remarks>
/// Most hosts should not implement this interface by hand. Use the shipped
/// <see cref="SandboxHostWorkerClient"/> reference adapter on the worker side of the boundary, which
/// re-prepares the plan from its module and policy and produces a validator-compliant envelope.
/// </remarks>
public interface ISandboxWorkerClient
{
    ValueTask<SandboxExecutionResult> ExecuteInWorkerAsync(
        ExecutionPlan plan,
        string entrypoint,
        SandboxValue input,
        SandboxExecutionOptions options,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Reference <see cref="ISandboxWorkerClient"/> that bridges a worker request to a worker-side
/// <see cref="SandboxHost"/>. The worker independently re-prepares the plan from the transmitted
/// module and policy instead of trusting the requesting host's signed plan, then executes it with
/// the supplied (in-process) options. When the worker is hosted in a separate process, container,
/// or restricted account, this provides a real out-of-process boundary with a documented envelope.
/// </summary>
/// <remarks>
/// The supplied factory is invoked lazily once per client instance so worker-side plan, compiled,
/// and hotness caches can survive across requests. Prepared plans retain only the 128 most recently
/// used request identities; an evicted identity is re-prepared on its next request. The worker host's
/// bindings must match the requesting host's bindings; otherwise the re-prepared identity hashes
/// diverge and the requesting host fails the result closed. Re-preparation or execution failures
/// are surfaced as a closed, fail-safe error result.
/// </remarks>
public sealed class SandboxHostWorkerClient : ISandboxWorkerClient, IDisposable
{
    private readonly WorkerPreparedPlanCache _preparedPlans = new();
    private Lazy<SandboxHost>? _workerHost;

    public SandboxHostWorkerClient(Func<SandboxHost> hostFactory)
    {
        ArgumentNullException.ThrowIfNull(hostFactory);
        _workerHost = new Lazy<SandboxHost>(
            () => hostFactory() ?? throw new InvalidOperationException("worker host factory returned null"),
            LazyThreadSafetyMode.ExecutionAndPublication);
    }

    public async ValueTask<SandboxExecutionResult> ExecuteInWorkerAsync(
        ExecutionPlan plan,
        string entrypoint,
        SandboxValue input,
        SandboxExecutionOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(entrypoint);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);
        EnsureInProcessOptions(options);
        cancellationToken.ThrowIfCancellationRequested();

        var workerHost = WorkerHost();
        ExecutionPlan workerPlan;
        try
        {
            workerPlan = await PrepareWorkerPlanAsync(workerHost, plan, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (SandboxValidationException)
        {
            return Execution.SandboxHost.WorkerIsolationFailedResult(
                plan,
                options,
                new SandboxError(SandboxErrorCode.HostFailure, "worker process execution failed"));
        }

        return await workerHost
            .ExecuteAsync(workerPlan, entrypoint, input, options, cancellationToken)
            .ConfigureAwait(false);
    }

    public void Dispose()
    {
        // Detach the factory, created host, or cached factory failure as one ownership unit.
        var workerHost = Interlocked.Exchange(ref _workerHost, null);
        if (workerHost is null)
        {
            return;
        }

        _preparedPlans.Dispose();
        if (workerHost.IsValueCreated)
        {
            workerHost.Value.Dispose();
        }
    }

    private async ValueTask<ExecutionPlan> PrepareWorkerPlanAsync(
        SandboxHost workerHost,
        ExecutionPlan plan,
        CancellationToken cancellationToken)
    {
        if (_preparedPlans.TryGet(plan, out var cached))
        {
            return cached;
        }

        // The request's token expires with the plan's wall time. Preparation is bounded and its result is kept for later
        // requests, so cancelling it would make every request of a plan that is slow to prepare start over and time out.
        cancellationToken.ThrowIfCancellationRequested();
        var prepared = await workerHost
            .PrepareAsync(plan.Module, plan.Policy, CancellationToken.None)
            .ConfigureAwait(false);
        _preparedPlans.TryAdd(plan, prepared);
        return prepared;
    }

    private SandboxHost WorkerHost()
    {
        var lazyHost = Volatile.Read(ref _workerHost);
        ObjectDisposedException.ThrowIf(lazyHost is null, this);
        var workerHost = lazyHost.Value;
        if (Volatile.Read(ref _workerHost) is not null)
        {
            return workerHost;
        }

        workerHost.Dispose();
        throw new ObjectDisposedException(GetType().FullName);
    }

    private static void EnsureInProcessOptions(SandboxExecutionOptions options)
    {
        if (options.Isolation != SandboxIsolation.InProcess)
        {
            throw new ArgumentException(
                "SandboxHostWorkerClient accepts only in-process execution options.",
                nameof(options));
        }
    }
}

public sealed record SandboxWorkerProfile(
    bool OutOfProcess,
    bool SecretsIsolated,
    bool ResourceLimitsConfigured)
{
    public static SandboxWorkerProfile HardenedOutOfProcess { get; } = new(
        OutOfProcess: true,
        SecretsIsolated: true,
        ResourceLimitsConfigured: true);

    internal bool SatisfiesWorkerProcess
        => OutOfProcess && SecretsIsolated && ResourceLimitsConfigured;

    internal IReadOnlyDictionary<string, string> ToAuditFields()
        => new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["outOfProcess"] = OutOfProcess.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["secretsIsolated"] = SecretsIsolated.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["resourceLimitsConfigured"] = ResourceLimitsConfigured.ToString(System.Globalization.CultureInfo.InvariantCulture)
        };
}

internal sealed record ConfiguredSandboxWorker(
    ISandboxWorkerClient Client,
    SandboxWorkerProfile Profile);
