using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Policies;
using DotBoxD.Kernels.Runtime;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Kernels.Serialization.Json.Hosting;
using SandboxHost = DotBoxD.Hosting.Execution.SandboxHost;

namespace DotBoxD.Kernels.Tests.Compiled.Core;

// Compiled runs with async bindings start on a dedicated worker thread. Once an entrypoint's bindings have been
// completing synchronously, runs stay on the caller (no thread hand-off); a binding that does go pending is still
// awaited (bounded by the wall-time budget and cancellation) and sends the next runs back to the worker.
public sealed class CompiledInlineAsyncRunTests
{
    private const string WorkerThreadName = "DotBoxD compiled async worker";
    private static readonly AsyncLocal<string?> Ambient = new();

    [Fact]
    public Task Synchronously_completing_async_bindings_move_runs_onto_the_caller() => Task.Run(async () =>
    {
        var binding = new SwitchableBinding();
        using var fixture = await Fixture.CreateAsync(binding, TimeSpan.FromSeconds(10));

        for (var i = 0; i < AsyncBindingCompletionHistory.InitialSynchronousRuns; i++)
        {
            Assert.Equal(42, await fixture.RunValueAsync());
            Assert.Equal(WorkerThreadName, binding.LastThreadName);
        }

        Assert.Equal(42, await fixture.RunValueAsync());
        Assert.NotEqual(WorkerThreadName, binding.LastThreadName);
    });

    [Fact]
    public Task Pending_binding_on_the_caller_completes_and_sends_next_runs_to_the_worker() => Task.Run(async () =>
    {
        var binding = new SwitchableBinding();
        using var fixture = await Fixture.CreateAsync(binding, TimeSpan.FromSeconds(10));
        await fixture.WarmUpInlineAsync(binding);

        binding.Pending = () => Task.Delay(20);
        Assert.Equal(42, await fixture.RunValueAsync());
        Assert.NotEqual(WorkerThreadName, binding.LastThreadName);

        binding.Pending = null;
        Assert.Equal(42, await fixture.RunValueAsync());
        Assert.Equal(WorkerThreadName, binding.LastThreadName);
    });

    [Fact]
    public Task Pending_binding_on_the_caller_still_hits_the_wall_time_budget() => Task.Run(async () =>
    {
        var binding = new SwitchableBinding();
        using var fixture = await Fixture.CreateAsync(binding, TimeSpan.FromMilliseconds(200));
        await fixture.WarmUpInlineAsync(binding);
        var never = new TaskCompletionSource();
        binding.Pending = () => never.Task;

        var result = await fixture.RunAsync(CancellationToken.None);

        Assert.NotEqual(WorkerThreadName, binding.LastThreadName);
        Assert.False(result.Succeeded);
        Assert.Equal(SandboxErrorCode.Timeout, result.Error?.Code);
    });

    [Fact]
    public Task Pending_binding_on_the_caller_still_observes_cancellation() => Task.Run(async () =>
    {
        var binding = new SwitchableBinding();
        using var fixture = await Fixture.CreateAsync(binding, TimeSpan.FromSeconds(30));
        await fixture.WarmUpInlineAsync(binding);
        var never = new TaskCompletionSource();
        binding.Pending = () => never.Task;
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        var result = await fixture.RunAsync(cancellation.Token);

        Assert.NotEqual(WorkerThreadName, binding.LastThreadName);
        Assert.False(result.Succeeded);
        Assert.Equal(SandboxErrorCode.Cancelled, result.Error?.Code);
    });

    [Fact]
    public Task Runs_on_the_caller_see_its_context_and_do_not_leak_into_it() => Task.Run(async () =>
    {
        var binding = new SwitchableBinding();
        using var fixture = await Fixture.CreateAsync(binding, TimeSpan.FromSeconds(10));
        await fixture.WarmUpInlineAsync(binding);
        Ambient.Value = "caller";
        binding.OnInvoke = () => Ambient.Value = "leaked";

        Assert.Equal(42, await fixture.RunValueAsync());

        Assert.Equal("caller", binding.SeenAmbient);
        Assert.Equal("caller", Ambient.Value);
        Assert.NotEqual(WorkerThreadName, binding.LastThreadName);
    });

    [Fact]
    public Task Callers_with_a_synchronization_context_keep_using_the_worker() => Task.Run(async () =>
    {
        var binding = new SwitchableBinding();
        using var fixture = await Fixture.CreateAsync(binding, TimeSpan.FromSeconds(10));
        await fixture.WarmUpInlineAsync(binding);

        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new SynchronizationContext());
        try
        {
            var pending = fixture.RunValueAsync();
            SynchronizationContext.SetSynchronizationContext(previous);
            Assert.Equal(42, await pending);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        Assert.Equal(WorkerThreadName, binding.LastThreadName);
    });

    private sealed class SwitchableBinding
    {
        public Func<Task>? Pending { get; set; }

        public string? LastThreadName { get; private set; }

        public string? SeenAmbient { get; private set; }

        public Action? OnInvoke { get; set; }

        public BindingDescriptor Descriptor => new(
            "test.switchable",
            SemVersion.One,
            [],
            SandboxType.I32,
            SandboxEffect.Cpu,
            null,
            BindingCostModel.Fixed(1),
            AuditLevel.None,
            BindingSafety.PureHostFacade,
            (_, _, cancellationToken) => Invoke(cancellationToken),
            CompiledBinding.RuntimeStub(typeof(CompiledRuntime).FullName!, nameof(CompiledRuntime.CallBinding)))
        {
            IsAsync = true
        };

        private ValueTask<SandboxValue> Invoke(CancellationToken cancellationToken)
        {
            LastThreadName = Thread.CurrentThread.Name;
            SeenAmbient = Ambient.Value;
            OnInvoke?.Invoke();
            var pending = Pending;
            return pending is null
                ? ValueTask.FromResult(SandboxValue.FromInt32(42))
                : AwaitAsync(pending(), cancellationToken);
        }

        private static async ValueTask<SandboxValue> AwaitAsync(Task pending, CancellationToken cancellationToken)
        {
            await pending.WaitAsync(cancellationToken).ConfigureAwait(false);
            return SandboxValue.FromInt32(42);
        }
    }

    private sealed class Fixture(SandboxHost host, ExecutionPlan plan) : IDisposable
    {
        public static async Task<Fixture> CreateAsync(SwitchableBinding binding, TimeSpan wallTime)
        {
            var host = SandboxHost.Create(builder =>
            {
                builder.AddBinding(binding.Descriptor);
                builder.UseInterpreter();
                builder.UseCompilerIfAvailable();
            });
            var module = await host.ImportJsonAsync(CallModuleJson);
            var plan = await host.PrepareAsync(
                module,
                SandboxPolicyBuilder.Create().AllowRuntimeAsync().WithFuel(1_000).WithWallTime(wallTime).Build());
            return new Fixture(host, plan);
        }

        public async Task WarmUpInlineAsync(SwitchableBinding binding)
        {
            for (var i = 0; i <= AsyncBindingCompletionHistory.InitialSynchronousRuns; i++)
            {
                Assert.Equal(42, await RunValueAsync());
            }

            Assert.NotEqual(WorkerThreadName, binding.LastThreadName);
        }

        public async Task<int> RunValueAsync()
        {
            var result = await RunAsync(CancellationToken.None);
            Assert.True(result.Succeeded, result.Error?.SafeMessage);
            Assert.Equal(ExecutionMode.Compiled, result.ActualMode);
            return ((I32Value)result.Value!).Value;
        }

        public async Task<SandboxExecutionResult> RunAsync(CancellationToken cancellationToken)
            => await host.ExecuteAsync(
                plan,
                "main",
                SandboxValue.Unit,
                new SandboxExecutionOptions { Mode = ExecutionMode.Compiled, AllowFallbackToInterpreter = false },
                cancellationToken);

        public void Dispose() => host.Dispose();
    }

    private const string CallModuleJson = """
        {
          "id": "async-inline-binding",
          "version": "1.0.0",
          "targetSandboxVersion": "1.0.0",
          "functions": [
            {
              "id": "main",
              "visibility": "entrypoint",
              "parameters": [],
              "returnType": "I32",
              "body": [
                { "op": "return", "value": { "call": "test.switchable", "args": [] } }
              ]
            }
          ]
        }
        """;
}
