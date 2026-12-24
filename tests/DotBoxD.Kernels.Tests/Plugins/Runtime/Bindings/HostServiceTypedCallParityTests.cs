using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Policies;
using DotBoxD.Kernels.Sandbox;

namespace DotBoxD.Kernels.Tests.Plugins.Runtime.Bindings;

// Host-service calls with plain scalar parameters skip the object-array argument path. The kernel must see the same
// values, and the audit the same events (an entity resource for a string first argument), in both execution modes.
public sealed class HostServiceTypedCallParityTests
{
    private const string Capability = "probe.typed.read";
    private const string DescribeId = "host.probe.typed.describe";
    private const string OffsetId = "host.probe.typed.offset";
    private const string TwiceId = "host.probe.typed.twice";
    private static readonly SourceSpan Span = new(1, 1);

    [Fact]
    public async Task Typed_host_calls_match_the_interpreter_in_value_usage_and_audit()
    {
        var world = new World();
        using var host = SandboxHost.Create(builder =>
        {
            builder.AddBindingsFrom<IWorld>(world);
            builder.UseInterpreter();
            builder.UseCompilerIfAvailable();
        });
        var plan = await host.PrepareAsync(Module(), Policy());

        var interpreted = await RunAsync(host, plan, ExecutionMode.Interpreted);
        var compiled = await RunAsync(host, plan, ExecutionMode.Compiled);

        Assert.True(interpreted.Succeeded, interpreted.Error?.SafeMessage);
        Assert.True(compiled.Succeeded, compiled.Error?.SafeMessage);
        Assert.Equal(ExecutionMode.Compiled, compiled.ActualMode);
        // Offset("seen:dot-7", Twice(3)) = 10 + 6.
        Assert.Equal(16, ((I32Value)interpreted.Value!).Value);
        Assert.Equal(16, ((I32Value)compiled.Value!).Value);
        Assert.Equal(interpreted.ResourceUsage.HostCalls, compiled.ResourceUsage.HostCalls);
        Assert.Equal(BindingCalls(interpreted), BindingCalls(compiled));
        Assert.Equal(
            [
                (DescribeId, "entity:dot-7", true),
                (TwiceId, TwiceId, true),
                (OffsetId, "entity:seen:dot-7", true)
            ],
            BindingCalls(compiled).Where(call => call.Resource is not null).ToArray());
    }

    private static (string? Binding, string? Resource, bool Success)[] BindingCalls(SandboxExecutionResult result)
        => result.AuditEvents
            .Where(e => e.Kind == "BindingCall")
            .Select(e => (e.BindingId, e.ResourceId, e.Success))
            .ToArray();

    private static ValueTask<SandboxExecutionResult> RunAsync(SandboxHost host, ExecutionPlan plan, ExecutionMode mode)
        => host.ExecuteAsync(
            plan,
            "main",
            SandboxValue.Unit,
            new SandboxExecutionOptions { Mode = mode, AllowFallbackToInterpreter = false });

    private static SandboxPolicy Policy()
        => SandboxPolicyBuilder.Create()
            .Grant(Capability, new { }, SandboxEffect.HostStateRead)
            .AllowRuntimeAsync()
            .WithFuel(10_000)
            .WithMaxHostCalls(10)
            .WithWallTime(TimeSpan.FromSeconds(5))
            .Build();

    private static SandboxModule Module()
    {
        var describe = Call(DescribeId, new LiteralExpression(SandboxValue.FromString("dot-7"), Span));
        var twice = Call(TwiceId, new LiteralExpression(SandboxValue.FromInt32(3), Span));
        return new SandboxModule(
            "host-service-typed-call-parity",
            SemVersion.One,
            SemVersion.One,
            [],
            [
                new SandboxFunction(
                    "main",
                    true,
                    [],
                    SandboxType.I32,
                    [new ReturnStatement(Call(OffsetId, describe, twice), Span)])
            ],
            new Dictionary<string, string>(StringComparer.Ordinal));
    }

    private static CallExpression Call(string id, params Expression[] arguments) => new(id, arguments, null, Span);

    private interface IWorld
    {
        [HostBinding(DescribeId, Capability, SandboxEffect.Cpu | SandboxEffect.Alloc | SandboxEffect.HostStateRead)]
        string Describe(string id);

        [HostBinding(OffsetId, Capability, SandboxEffect.Cpu | SandboxEffect.HostStateRead)]
        ValueTask<int> Offset(string id, int delta);

        [HostBinding(TwiceId, Capability, SandboxEffect.Cpu | SandboxEffect.HostStateRead)]
        int Twice(int value);
    }

    private sealed class World : IWorld
    {
        public string Describe(string id) => "seen:" + id;

        public ValueTask<int> Offset(string id, int delta) => ValueTask.FromResult(id.Length + delta);

        public int Twice(int value) => value * 2;
    }
}
