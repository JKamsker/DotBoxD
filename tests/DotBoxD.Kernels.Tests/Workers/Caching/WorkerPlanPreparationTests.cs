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
    public async Task Requests_that_waited_together_do_not_run_one_after_another()
    {
        const int requests = 3;
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        using var together = new Barrier(requests);
        using var cancellation = new CancellationTokenSource();
        var plan = await PlanAsync();
        using var worker = new SandboxHostWorkerClient(() => Host((_, _) =>
        {
            entered.Set();
            release.Wait(Patience);
        }));
        try
        {
            var running = Enumerable.Range(0, requests).Select(_ => RunAsync()).ToArray();
            Assert.True(entered.Wait(Patience), "preparation did not start");
            release.Set();

            Assert.All(await Task.WhenAll(running), Assert.True);
        }
        finally
        {
            release.Set();
        }

        // Every request blocks its thread until all of them got their result, as a slow kernel would. The first await
        // returns while the plan is prepared, so all requests wait for the same preparation.
        async Task<bool> RunAsync()
        {
            var result = await Execute(worker, plan, cancellation.Token).ConfigureAwait(false);
            return result.Succeeded && together.SignalAndWait(Patience);
        }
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

            // Without the inner exception, the preparation ran to its end and only then found its host disposed.
            var ended = await Assert.ThrowsAsync<ObjectDisposedException>(() => request.WaitAsync(Patience));
            Assert.IsAssignableFrom<OperationCanceledException>(ended.InnerException);
        }
        finally
        {
            release.Set();
        }
    }

    [Fact]
    public async Task A_plan_waits_while_too_many_others_are_prepared()
    {
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        using var abandoned = new CancellationTokenSource();
        using var impatient = new CancellationTokenSource();
        var started = 0;
        var (one, other) = (await PlanAsync(), await PlanAsync("other-policy"));
        using var cache = new WorkerPreparedPlanCache();
        using var host = Host((_, _) =>
        {
            Interlocked.Increment(ref started);
            entered.Set();
            release.Wait(Patience);
        });
        var preparations = new WorkerPlanPreparations(cache, maxRunning: 1);
        try
        {
            var first = preparations.PrepareAsync(host, one, abandoned.Token);
            Assert.True(entered.Wait(Patience), "preparation did not start");
            abandoned.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first.WaitAsync(Patience));

            // Nobody waits for the first plan any more, but it still counts.
            var givesUp = preparations.PrepareAsync(host, other, impatient.Token);
            var waits = preparations.PrepareAsync(host, other, CancellationToken.None);
            var joins = preparations.PrepareAsync(host, one, CancellationToken.None);
            impatient.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => givesUp.WaitAsync(Patience));

            // A preparation starts on another thread, so one that should not start needs a moment to show itself.
            Assert.False(SpinWait.SpinUntil(() => Volatile.Read(ref started) > 1, TimeSpan.FromMilliseconds(300)));

            release.Set();
            await Task.WhenAll(waits, joins).WaitAsync(Patience);
            Assert.Equal(2, started);
        }
        finally
        {
            release.Set();
        }
    }

    [Fact]
    public async Task Cancellation_after_capacity_signal_does_not_start_the_waiting_preparation()
    {
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        using var cancellation = new CancellationTokenSource();
        var started = 0;
        var (one, other) = (await PlanAsync(), await PlanAsync("other-policy"));
        using var cache = new WorkerPreparedPlanCache();
        using var host = Host((_, _) =>
        {
            Interlocked.Increment(ref started);
            entered.Set();
            release.Wait(Patience);
        });
        var preparations = new WorkerPlanPreparations(cache, maxRunning: 1);
        try
        {
            var first = preparations.PrepareAsync(host, one, CancellationToken.None);
            Assert.True(entered.Wait(Patience), "preparation did not start");

            // Register before the waiter so cancellation runs after the capacity signal completes but before the
            // waiter's continuation can re-enter the admission loop.
            var ended = (TaskCompletionSource)typeof(WorkerPlanPreparations)
                .GetField("_ended", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                .GetValue(preparations)!;
            _ = ended.Task.ContinueWith(
                _ => cancellation.Cancel(),
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);

            var waiting = preparations.PrepareAsync(host, other, cancellation.Token);
            release.Set();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting.WaitAsync(Patience));
            await first.WaitAsync(Patience);
            Assert.Equal(1, Volatile.Read(ref started));
        }
        finally
        {
            release.Set();
        }
    }

    private static ValueTask<SandboxExecutionResult> Execute(
        SandboxHostWorkerClient worker, ExecutionPlan plan, CancellationToken cancellationToken = default)
        => worker.ExecuteInWorkerAsync(plan, "main", SandboxValue.Unit, Options, cancellationToken);

    private static async Task<ExecutionPlan> PlanAsync(string policyId = "worker-preparation-policy")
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
            policyId,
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
