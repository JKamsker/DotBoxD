using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Policies;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Kernels.Tests._TestSupport;

namespace DotBoxD.Kernels.Tests.Validation.Budget;

public sealed class FunctionAnalysisCostTests
{
    private static readonly SourceSpan Span = new(0, 0);

    // Each scope's table then has 37 slots, and all its locals and the one that is read would share one of them.
    [Fact]
    public void Locals_that_are_numbered_to_collide_are_looked_up_quickly()
    {
        const int slots = 37;
        const int levels = 500;
        var condition = new LiteralExpression(SandboxValue.FromBool(true), Span);
        var read = new VariableExpression("v0", Span);
        AssignmentStatement Assign(int local) => new("v" + local, read, Span);

        // Local 0 is read. This block numbers the others and ends before the nested blocks begin.
        var numbering = new WhileStatement(condition, [.. Enumerable.Range(1, slots * slots).Select(Assign)], Span);
        IReadOnlyList<Statement> body = [new ExpressionStatement(
            new CallExpression("list.of", [.. Enumerable.Repeat(read, 50_000)], null, Span), Span)];
        var own = Enumerable.Range(1, slots).Select(i => Assign(i * slots)).ToArray();
        for (var level = 0; level < levels; level++)
        {
            body = [.. own, new WhileStatement(condition, body, Span)];
        }

        var elapsed = Preparation([new Parameter("v0", SandboxType.I32)], [numbering, .. body], SandboxPolicyBuilder.Create());

        Assert.InRange(elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(3));
    }

    // Every list.of has a new type around the same 1,000 fields, so all of them were checked for each call.
    [Fact]
    public void A_type_that_wraps_a_checked_type_is_checked_quickly()
    {
        var name = new string('T', 64);
        var record = SandboxType.Record([.. Enumerable.Repeat(SandboxType.Scalar(name), 1_015)]);
        Expression nested = new VariableExpression("value", Span);
        for (var level = 0; level < 6; level++)
        {
            nested = new CallExpression("list.of", [nested], null, Span);
        }

        var uses = Enumerable.Repeat<Statement>(new ExpressionStatement(nested, Span), 12_000);

        var elapsed = Preparation(
            [new Parameter("value", record)], [.. uses], SandboxPolicyBuilder.Create().DeclareOpaqueIdType(name));

        Assert.InRange(elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(1.5));
    }

    private static TimeSpan Preparation(
        IReadOnlyList<Parameter> parameters,
        IReadOnlyList<Statement> body,
        SandboxPolicyBuilder policy)
    {
        var end = new ReturnStatement(new LiteralExpression(SandboxValue.FromInt32(0), Span), Span);
        var module = new SandboxModule(
            "analysis-cost",
            SemVersion.One,
            SandboxLanguage.CurrentVersion,
            [],
            [
                new SandboxFunction("main", true, [], SandboxType.I32, [end]),
                new SandboxFunction("costly", false, parameters, SandboxType.I32, [.. body, end]),
            ],
            new Dictionary<string, string>());
        using var host = SandboxTestHost.Create();
        return AdversarialInput.ProcessorTime(() => host.PrepareAsync(module, policy.Build()).AsTask().GetAwaiter().GetResult());
    }
}
