using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Policies;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Plugins;
using DotBoxD.Plugins.Runtime;

namespace DotBoxD.Kernels.Tests.Plugins;

/// <summary>
/// Hand-written packages that reach a gated member below an event property. The package never declares the
/// capability unless a test says so, so only the host's own check can stop the read.
/// </summary>
public sealed class NestedEventReadCapabilityTests
{
    private const string Health = "event.read.monster.health";
    private const string Secret = "event.read.stats.secret";
    private static readonly SourceSpan Span = new(1, 1);

    public static TheoryData<string> GatedReads => new(Reads.Keys.Where(static name => name.StartsWith("gated", StringComparison.Ordinal)));

    public static TheoryData<string> UngatedReads => new(Reads.Keys.Where(static name => name.StartsWith("open", StringComparison.Ordinal)));

    // Monster fields: 0 Name, 1 Health (gated), 2 Stats. Stats fields: 0 Level, 1 Secret (gated).
    private static readonly Dictionary<string, (Expression Condition, string[] Missing)> Reads = new(StringComparer.Ordinal)
    {
        ["gated member"] = (IsPositive(Get(Var("e_Monster"), 1)), [Health]),
        ["gated member two levels down"] = (IsPositive(Get(Get(Var("e_Monster"), 2), 1)), [Secret]),
        ["gated member of a list item"] = (IsPositive(Get(Call("list.get", Var("e_Monsters"), Int(0)), 1)), [Health]),
        ["gated member of a map value"] = (IsPositive(Get(Call("map.get", Var("e_ByName"), Text("orc")), 1)), [Health]),
        ["gated member in a list index"] = (
            IsPositive(Get(Get(Call("list.get", Var("e_Monsters"), Get(Var("e_Monster"), 1)), 2), 0)), [Health]),
        ["gated nested record used whole"] = (
            new BinaryExpression(Get(Var("e_Monster"), 2), "==", Get(Var("e_Monster"), 2), Span), [Secret]),
        ["gated record used whole"] = (
            new BinaryExpression(Var("e_Monster"), "==", Var("e_Monster"), Span), [Health, Secret]),
        ["gated list copied into another list"] = (
            IsPositive(Call("list.count", Call("list.add", Var("e_Monsters"), Var("e_Monster")))), [Health, Secret]),
        ["open member"] = (
            new BinaryExpression(Get(Var("e_Monster"), 0), "==", Text("orc"), Span), []),
        ["open member two levels down"] = (IsPositive(Get(Get(Var("e_Monster"), 2), 0)), []),
        ["open member of a list item"] = (
            new BinaryExpression(Get(Call("list.get", Var("e_Monsters"), Int(0)), 0), "==", Text("orc"), Span), []),
        ["open list count"] = (IsPositive(Call("list.count", Var("e_Monsters"))), []),
        ["open map lookup"] = (Call("map.containsKey", Var("e_ByName"), Text("orc")), []),
    };

    [Theory]
    [MemberData(nameof(GatedReads))]
    public async Task Undeclared_nested_read_is_rejected(string read)
    {
        var (condition, missing) = Reads[read];

        var exception = await Assert.ThrowsAsync<SandboxValidationException>(() => RunAsync([Return(condition)]));

        var diagnostic = Assert.Single(exception.Diagnostics);
        Assert.Equal("DBXK044", diagnostic.Code);
        Assert.Contains(
            $"(missing: {string.Join(", ", missing.Select(static id => "ShouldHandle: " + id))}).",
            diagnostic.Message,
            StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(GatedReads))]
    public async Task Declared_and_granted_nested_read_runs(string read)
    {
        var (condition, missing) = Reads[read];

        Assert.True(await RunAsync([Return(condition)], missing));
    }

    [Theory]
    [MemberData(nameof(UngatedReads))]
    public async Task Ungated_read_next_to_a_gated_member_needs_no_capability(string read)
        => Assert.True(await RunAsync([Return(Reads[read].Condition)]));

    [Fact]
    public async Task Copying_a_record_to_a_local_does_not_hide_the_read()
        => await AssertHealthAndSecretMissing(
        [
            new AssignmentStatement("copy", Var("e_Monster"), Span),
            Return(IsPositive(Get(Var("copy"), 1))),
        ]);

    [Fact]
    public async Task Wrapping_a_record_does_not_hide_the_read()
        => await AssertHealthAndSecretMissing(
        [
            Return(IsPositive(Get(Get(
                new CallExpression("record.new", [Var("e_Monster")], SandboxType.Record([TypeOf("e_Monster")]), Span), 0), 1))),
        ]);

    [Fact]
    public async Task Passing_a_record_to_a_helper_function_does_not_hide_the_read()
        => await AssertHealthAndSecretMissing(
            [Return(Call("IsHurt", Var("e_Monster")))],
            new SandboxFunction(
                "IsHurt",
                false,
                [new Parameter("monster", TypeOf("e_Monster"))],
                SandboxType.Bool,
                [Return(IsPositive(Get(Var("monster"), 1)))]));

    [Fact]
    public async Task Reads_inside_nested_statements_are_found()
    {
        var read = new ExpressionStatement(Get(Var("e_Monster"), 1), Span);
        var never = new LiteralExpression(SandboxValue.FromBool(false), Span);
        Statement[] containers =
        [
            new IfStatement(never, [read], [], Span),
            new IfStatement(never, [], [read], Span),
            new IfStatement(IsPositive(Get(Var("e_Monster"), 1)), [], [], Span),
            new WhileStatement(never, [read], Span),
            new ForRangeStatement("i", Int(0), Int(1), [read], Span),
            new ForRangeStatement("i", Int(0), Get(Var("e_Monster"), 1), [], Span),
        ];
        foreach (var container in containers)
        {
            var exception = await Assert.ThrowsAsync<SandboxValidationException>(
                () => RunAsync([container, Return(new LiteralExpression(SandboxValue.FromBool(true), Span))]));
            Assert.Contains(Health, Assert.Single(exception.Diagnostics).Message, StringComparison.Ordinal);
        }
    }

    private static async Task AssertHealthAndSecretMissing(Statement[] body, params SandboxFunction[] helpers)
    {
        var exception = await Assert.ThrowsAsync<SandboxValidationException>(() => RunAsync(body, helpers: helpers));
        var message = Assert.Single(exception.Diagnostics).Message;
        Assert.Contains(Health, message, StringComparison.Ordinal);
        Assert.Contains(Secret, message, StringComparison.Ordinal);
    }

    private static async Task<bool> RunAsync(
        Statement[] shouldHandle,
        string[]? capabilities = null,
        SandboxFunction[]? helpers = null)
    {
        capabilities ??= [];
        var policy = SandboxPolicyBuilder.Create()
            .WithFuel(10_000)
            .WithMaxHostCalls(10)
            .WithWallTime(TimeSpan.FromSeconds(10));
        foreach (var capability in capabilities)
        {
            policy.Grant(capability, new { }, SandboxEffect.None);
        }

        using var server = PluginServer.Create(defaultPolicy: policy.Build());
        var kernel = await server.InstallAsync(Package(shouldHandle, capabilities, helpers ?? []));
        var orc = new MonsterView("orc", 10, new StatsView(3, 7));
        return await kernel.ShouldHandleAsync(
            Adapter,
            new NestedGatedEvent(orc, [orc, orc, orc, orc, orc, orc, orc, orc, orc, orc, orc], new() { ["orc"] = orc }));
    }

    private static PluginPackage Package(Statement[] shouldHandle, string[] capabilities, SandboxFunction[] helpers)
    {
        var allocates = shouldHandle.OfType<ReturnStatement>().Any(static returned => Allocates(returned.Value));
        return PluginPackage.Create(
            new PluginManifest(
                "nested-gated",
                "IEventKernel<NestedGatedEvent>",
                ExecutionMode.Interpreted,
                allocates ? [nameof(SandboxEffect.Cpu), nameof(SandboxEffect.Alloc)] : [nameof(SandboxEffect.Cpu)],
                [],
                [new HookSubscriptionManifest(nameof(NestedGatedEvent), "NestedGatedKernel")])
            {
                RequiredCapabilities = capabilities
            },
            new SandboxModule(
                "nested-gated",
                SemVersion.One,
                SemVersion.One,
                [],
                [
                    new SandboxFunction("ShouldHandle", true, Adapter.Parameters, SandboxType.Bool, shouldHandle),
                    new SandboxFunction(
                        "Handle",
                        true,
                        Adapter.Parameters,
                        SandboxType.Unit,
                        [Return(new LiteralExpression(SandboxValue.Unit, Span))]),
                    .. helpers,
                ],
                new Dictionary<string, string>
                {
                    ["pluginId"] = "nested-gated",
                    ["kernel"] = "NestedGatedKernel"
                }));
    }

    private static bool Allocates(Expression expression)
        => expression switch
        {
            CallExpression call => call.Name is "record.new" or "list.add" ||
                call.Arguments.Any(Allocates),
            BinaryExpression binary => Allocates(binary.Left) || Allocates(binary.Right),
            LiteralExpression literal => literal.Value is StringValue,
            _ => false
        };

    private static ConventionEventAdapter<NestedGatedEvent> Adapter { get; } = ConventionEventAdapter<NestedGatedEvent>.Create();

    private static SandboxType TypeOf(string parameter)
        => Adapter.Parameters.Single(candidate => string.Equals(candidate.Name, parameter, StringComparison.Ordinal)).Type;

    private static ReturnStatement Return(Expression value) => new(value, Span);

    private static VariableExpression Var(string name) => new(name, Span);

    private static LiteralExpression Int(int value) => new(SandboxValue.FromInt32(value), Span);

    private static LiteralExpression Text(string value) => new(SandboxValue.FromString(value), Span);

    private static CallExpression Call(string name, params Expression[] arguments) => new(name, arguments, null, Span);

    private static CallExpression Get(Expression record, int index) => Call("record.get", record, Int(index));

    private static BinaryExpression IsPositive(Expression value) => new(value, ">", Int(0), Span);

    private sealed record StatsView(int Level, [property: Capability(Secret)] int Secret);

    private sealed record MonsterView(string Name, [property: Capability(Health)] int Health, StatsView Stats);

    private sealed record NestedGatedEvent(
        MonsterView Monster,
        List<MonsterView> Monsters,
        Dictionary<string, MonsterView> ByName);
}
