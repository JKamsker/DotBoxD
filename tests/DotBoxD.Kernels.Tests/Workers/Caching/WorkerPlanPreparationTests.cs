using DotBoxD.Hosting;
using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Runtime;
using DotBoxD.Kernels.Sandbox;

namespace DotBoxD.Kernels.Tests.Workers;

public sealed class WorkerPlanPreparationTests
{
    private const string BindingId = "custom.read";
    private const string CapabilityId = "custom.data.read";
    private static readonly SourceSpan Span = new(0, 0);
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);
    private static readonly SandboxExecutionOptions Options = new() { Mode = ExecutionMode.Interpreted };

    // A request's token expires with the plan's wall time. The request must end then, but if that dropped the
    // preparation, a plan that is slow to prepare would time out on every request.
    [Fact]
    public async Task An_expired_request_returns_at_once_and_later_requests_use_its_preparation()
    {
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        using var firstRequest = new CancellationTokenSource();
        var preparations = 0;
        var plan = await PlanAsync();
        using var worker = new SandboxHostWorkerClient(() => Host((_, _) =>
        {
            Interlocked.Increment(ref preparations);
            entered.Set();
            release.Wait(Patience);
        }));
        try
        {
            var first = Task.Run(async () => await Execute(worker, plan, firstRequest.Token));
            Assert.True(entered.Wait(Patience), "preparation did not start");
            var second = Task.Run(async () => await Execute(worker, plan));

            firstRequest.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first.WaitAsync(Patience));
            Assert.False(second.IsCompleted);

            release.Set();
            Assert.True((await second.WaitAsync(Patience)).Succeeded);
            Assert.True((await Execute(worker, plan)).Succeeded);
            Assert.Equal(1, preparations);
        }
        finally
        {
            release.Set();
        }
    }

    [Fact]
    public async Task A_failed_preparation_is_not_kept()
    {
        var preparations = 0;
        var plan = await PlanAsync();
        using var worker = new SandboxHostWorkerClient(() => Host((_, diagnostics) =>
        {
            if (Interlocked.Increment(ref preparations) == 1)
            {
                diagnostics.Add(new SandboxDiagnostic("E-TEST", "refused"));
            }
        }));

        Assert.False((await Execute(worker, plan)).Succeeded);
        Assert.True((await Execute(worker, plan)).Succeeded);
        Assert.Equal(2, preparations);
    }

    [Fact]
    public async Task Disposing_the_client_ends_a_running_preparation_and_its_requests()
    {
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var plan = await PlanAsync();
        using var worker = new SandboxHostWorkerClient(() => Host((_, _) =>
        {
            entered.Set();
            release.Wait(Patience);
        }));
        try
        {
            var request = Task.Run(async () => await Execute(worker, plan));
            Assert.True(entered.Wait(Patience), "preparation did not start");

            worker.Dispose();
            release.Set();

            await Assert.ThrowsAsync<ObjectDisposedException>(() => request.WaitAsync(Patience));
        }
        finally
        {
            release.Set();
        }
    }

    private static ValueTask<SandboxExecutionResult> Execute(
        SandboxHostWorkerClient worker, ExecutionPlan plan, CancellationToken cancellationToken = default)
        => worker.ExecuteInWorkerAsync(plan, "main", SandboxValue.Unit, Options, cancellationToken);

    private static async Task<ExecutionPlan> PlanAsync()
    {
        using var host = Host(static (_, _) => { });
        var unused = new IfStatement(
            new LiteralExpression(SandboxValue.FromBool(false), Span),
            [new ExpressionStatement(new CallExpression(BindingId, [], GenericType: null, Span), Span)],
            [],
            Span);
        var result = new ReturnStatement(new LiteralExpression(SandboxValue.Unit, Span), Span);
        var module = new SandboxModule(
            "worker-preparation",
            SemVersion.One,
            SandboxLanguage.CurrentVersion,
            [],
            [new SandboxFunction("main", IsEntrypoint: true, [], SandboxType.Unit, [unused, result])],
            new Dictionary<string, string>());
        var policy = new SandboxPolicy(
            "worker-preparation-policy",
            SandboxEffects.Pure | SandboxEffect.HostStateRead | SandboxEffect.Audit,
            [new CapabilityGrant(CapabilityId, new Dictionary<string, string>())],
            new ResourceLimits(MaxFuel: 1_000));
        return await host.PrepareAsync(module, policy);
    }

    private static SandboxHost Host(CapabilityGrantValidator onPrepare)
        => SandboxHost.Create(builder => builder
            .AddBinding(new BindingDescriptor(
                BindingId,
                SemVersion.One,
                [],
                SandboxType.Unit,
                SandboxEffect.HostStateRead | SandboxEffect.Audit,
                CapabilityId,
                BindingCostModel.Fixed(1),
                AuditLevel.PerCall,
                BindingSafety.ReadOnlyExternal,
                static (_, _, _) => ValueTask.FromResult(SandboxValue.Unit),
                CompiledBinding.RuntimeStub(typeof(CompiledRuntime).FullName!, nameof(CompiledRuntime.CallBinding)),
                onPrepare))
            .UseInterpreter());
}
