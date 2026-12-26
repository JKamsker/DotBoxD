using DotBoxD.Capabilities;
using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Policies;
using DotBoxD.Kernels.Runtime.Bindings;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Plugins.Inspection;

namespace DotBoxD.Kernels.Tests.Plugins.Inspection;

public sealed class PluginInspectionTests
{
    private static readonly SourceSpan Span = new(3, 4);
    private static readonly BindingRegistry Bindings = new BindingRegistryBuilder().AddTimeBindings().AddLogBindings().Build();

    [Fact]
    public void A_missing_grant_names_the_capability_its_binding_and_the_call_site()
    {
        var binding = SafeTimeBindings.NowUnixMillis.Id;
        var inspection = PluginInspection.Explain(ClockModule(), Bindings, SandboxPolicyBuilder.Create().Build());

        Assert.False(inspection.Accepted);
        var capability = Assert.Single(inspection.Capabilities);
        Assert.Equal(CapabilityDenialReason.NotGranted, capability.Decision.Reason);
        Assert.True(capability.Required);
        Assert.False(capability.Requested);
        Assert.Equal([binding], capability.Bindings);
        Assert.Contains(new LoweredOperation("main", "call", binding, 1, Span), inspection.Operations);
    }

    [Fact]
    public void Expiry_follows_the_policy_grant_clock()
    {
        var policy = SandboxPolicyBuilder.Create().GrantTimeNow().Build() with
        {
            Grants = [new CapabilityGrant("time.*", new Dictionary<string, string>(), DateTimeOffset.UnixEpoch.AddDays(1))],
            LogicalNow = DateTimeOffset.UnixEpoch
        };

        var expired = Assert.Single(PluginInspection.Explain(ClockModule(), Bindings, policy).Capabilities).Decision;
        Assert.Equal(CapabilityDenialReason.GrantExpired, expired.Reason);
        Assert.Contains("1970-01-02", expired.Detail, StringComparison.Ordinal);
        var logical = PluginInspection.Explain(ClockModule(), Bindings, policy with { Deterministic = true });
        Assert.True(Assert.Single(logical.Capabilities).Decision.Allowed);
        Assert.True(logical.Accepted);
    }

    [Theory]
    [InlineData("granted", CapabilityDenialReason.None)]
    [InlineData("not requested", CapabilityDenialReason.NotRequested)]
    [InlineData("not granted", CapabilityDenialReason.NotGranted)]
    [InlineData("expired", CapabilityDenialReason.GrantExpired)]
    [InlineData("no session", CapabilityDenialReason.SessionMissing)]
    public void A_shared_policy_decides_each_module_capability(string state, CapabilityDenialReason reason)
    {
        var identity = new PluginIdentity("inspected", "1.0.0");
        var id = SafeTimeBindings.NowUnixMillis.RequiredCapability!;
        var shared = new CapabilityPolicy(
            identity,
            1,
            state == "not requested" ? [] : [new DotBoxD.Capabilities.CapabilityRequest(id)],
            state == "not granted"
                ? []
                : [new DotBoxD.Capabilities.CapabilityGrant(id, expiresAt: state == "expired" ? DateTimeOffset.UnixEpoch : null)]);
        var policy = SandboxPolicyBuilder.Create().GrantTimeNow().WithCapabilityPolicy(shared).Build();

        var inspection = PluginInspection.Explain(
            ClockModule(), Bindings, policy, state == "no session" ? null : new CapabilitySession(identity, 1));

        Assert.Equal(reason, Assert.Single(inspection.Capabilities).Decision.Reason);
    }

    [Fact]
    public void Only_bindings_that_an_entrypoint_reaches_are_listed()
    {
        var module = ClockModule();
        var unused = module with
        {
            Functions = [.. PureModule().Functions, module.Functions[0] with { Id = "unused", IsEntrypoint = false }]
        };

        Assert.Empty(PluginInspection.Explain(unused, Bindings, SandboxPolicyBuilder.Create().Build()).Bindings);
    }

    [Fact]
    public void A_function_that_shadows_a_binding_is_not_listed_as_one()
    {
        var module = ClockModule();
        var shadowed = module with
        {
            Id = "",
            Functions = [.. module.Functions, PureModule().Functions[0] with { Id = SafeTimeBindings.NowUnixMillis.Id, IsEntrypoint = false }]
        };

        var inspection = PluginInspection.Explain(shadowed, Bindings, SandboxPolicyBuilder.Create().Build());

        Assert.False(inspection.Accepted);
        Assert.Empty(inspection.Capabilities);
    }

    [Fact]
    public void A_module_rejected_early_still_names_its_capabilities()
    {
        var module = Module(
            [new CapabilityRequest("shop.read", null)],
            new ExpressionStatement(Call("shop.unknown"), Span),
            new ExpressionStatement(Call(SafeTimeBindings.NowUnixMillis.Id), Span),
            new ReturnStatement(new LiteralExpression(SandboxValue.FromInt64(1), Span), Span));

        var inspection = PluginInspection.Explain(module, Bindings, SandboxPolicyBuilder.Create().Build());

        Assert.Contains(inspection.Diagnostics, diagnostic => diagnostic.Code == "E-CALL-UNKNOWN");
        Assert.Equal(["shop.read", "time.now"], inspection.Capabilities.Select(capability => capability.Decision.CapabilityId));
        Assert.All(inspection.Capabilities, capability => Assert.False(capability.Decision.Allowed));
    }

    [Fact]
    public void Operations_follow_evaluation_order_and_nesting()
    {
        var one = new LiteralExpression(SandboxValue.FromInt64(1), Span);
        var module = Module(
            [],
            new IfStatement(
                new BinaryExpression(one, "<", new VariableExpression("x", Span), Span),
                [new AssignmentStatement("x", one, Span)],
                [new ReturnStatement(one, Span)],
                Span));

        var operations = PluginInspection.Explain(module, Bindings, SandboxPolicyBuilder.Create().Build()).Operations;

        Assert.Equal(
            ["0 if ", "1 binary <", "2 literal I64", "2 var x", "1 set x", "2 literal I64", "1 return ", "2 literal I64"],
            operations.Select(operation => $"{operation.Depth} {operation.Kind} {operation.Name}"));
    }

    [Fact]
    public void A_shared_expression_graph_is_truncated_instead_of_exhausting_memory()
    {
        Expression shared = new LiteralExpression(SandboxValue.FromInt64(1), Span);
        for (var level = 0; level < 40; level++)
        {
            shared = new BinaryExpression(shared, "+", shared, Span);
        }

        var operations = LoweredOperationCollector.Collect(
            Module([], new ReturnStatement(shared, Span)), 1_000, out var truncated);

        Assert.True(truncated);
        Assert.Equal(1_000, operations.Count);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task Auto_explanation_matches_the_backend_the_host_uses(int runs)
    {
        using var host = SandboxHost.Create(builder => builder.UseInterpreter().UseCompilerIfAvailable());
        var plan = await host.PrepareAsync(PureModule(), SandboxPolicyBuilder.Create().Build());
        var options = new SandboxExecutionOptions { AutoCompileThreshold = 3 };
        SandboxExecutionResult result = null!;
        for (var run = 0; run < runs; run++)
        {
            result = await host.ExecuteAsync(plan, "main", SandboxValue.Unit, options);
        }

        Assert.True(result.Succeeded, result.Error?.SafeMessage);
        Assert.Equal(result.ActualMode, PluginInspection.ExplainExecution(plan, "main", options, runs).SelectedMode);
    }

    [Fact]
    public async Task Execution_explanation_names_what_blocks_the_compiler()
    {
        using var host = SandboxHost.Create();
        var plan = await host.PrepareAsync(PureModule(), SandboxPolicyBuilder.Create().Build());
        ExecutionExplanation Explain(SandboxExecutionOptions options, bool? compiler = null)
            => PluginInspection.ExplainExecution(plan, "main", options, runCount: 100, compilerAvailable: compiler);

        var compiled = new SandboxExecutionOptions { Mode = ExecutionMode.Compiled };
        Assert.Equal(ExecutionMode.Compiled, Explain(compiled).SelectedMode);
        Assert.Equal(ExecutionMode.Interpreted, Explain(compiled, compiler: false).SelectedMode);
        Assert.Contains("will fail", Explain(compiled with { AllowFallbackToInterpreter = false }, compiler: false).Reason, StringComparison.Ordinal);
        Assert.Contains("debug tracing", Explain(new() { EnableDebugTrace = true }).Reason, StringComparison.Ordinal);
        Assert.Equal(ExecutionMode.Interpreted, Explain(new() { Mode = ExecutionMode.Interpreted }).SelectedMode);
        Assert.Throws<ArgumentException>(() => Explain(new() { Isolation = SandboxIsolation.WorkerProcess }));
        Assert.Throws<ArgumentException>(() => PluginInspection.ExplainExecution(plan, "missing", compiled));
    }

    private static CallExpression Call(string name) => new(name, [], null, Span);

    private static SandboxModule ClockModule()
        => Module([], new ReturnStatement(Call(SafeTimeBindings.NowUnixMillis.Id), Span));

    private static SandboxModule PureModule()
        => Module([], new ReturnStatement(new LiteralExpression(SandboxValue.FromInt64(1), Span), Span));

    private static SandboxModule Module(IReadOnlyList<CapabilityRequest> requests, params Statement[] body)
        => new(
            "inspected",
            SemVersion.One,
            SemVersion.One,
            requests,
            [new SandboxFunction("main", true, [], SandboxType.I64, body)],
            new Dictionary<string, string>());
}
