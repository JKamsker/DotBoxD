using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Policies;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Kernels.Tests._TestSupport;

namespace DotBoxD.Kernels.Tests.PluginAnalyzer.Runtime;

/// <summary>Steps written by hand with statements in front of their value, as a loop needs.</summary>
public sealed class LoweredPipelineComposerPrefixTests
{
    private static readonly SourceSpan Span = new(1, 1);
    private static readonly Expression Current = Read("$dotboxd.current");

    [Fact]
    public async Task Steps_with_loops_compose_and_keep_their_locals_apart()
    {
        // Select(n => 0 + 1 + … + n-1).Where(sum => sum * sum > 40).Select(sum => 0 + 1 + … + sum-1)
        var module = LoweredPipelineComposer.Compose(new LoweredPipelineComposition(
            "loops",
            [
                SumOf("total", Read("i"), LoweredPipelineStepKind.Projection),
                SumOf("total", Current, LoweredPipelineStepKind.Filter),
                SumOf("total", Read("i"), LoweredPipelineStepKind.Projection),
            ],
            SandboxType.I32));
        var host = SandboxTestHost.Create();
        var plan = await host.PrepareAsync(module, SandboxPolicyBuilder.Create().WithFuel(1_000_000).Build());

        // 5 -> 0+1+2+3+4 = 10; the filter adds 10 ten times = 100, which passes; 10 -> 45.
        Assert.True(((BoolValue)(await RunAsync("ShouldHandle", 5)).Value!).Value);
        Assert.Equal(45, ((I32Value)(await RunAsync("Handle", 5)).Value!).Value);
        // 2 -> 1; the filter adds 1 once, which does not pass.
        Assert.False(((BoolValue)(await RunAsync("ShouldHandle", 2)).Value!).Value);

        async Task<SandboxExecutionResult> RunAsync(string function, int input)
        {
            var result = await host.ExecuteAsync(plan, function, SandboxValue.FromInt32(input));
            Assert.True(result.Succeeded, result.Error?.SafeMessage);
            return result;
        }
    }

    [Fact]
    public void A_prefix_cannot_return_or_reach_outside_its_step()
    {
        AssertRejected(new ReturnStatement(Current, Span), "cannot return");
        AssertRejected(new AssignmentStatement("$dotboxd.current", Current, Span), "yields its result through Value");
        AssertRejected(new AssignmentStatement("x", Read("current0"), Span), "'current0'");
    }

    private static void AssertRejected(Statement prefix, string reason)
    {
        var step = Step(LoweredPipelineStepKind.Projection, [prefix], Current);
        var rejected = Assert.Throws<NotSupportedException>(() => LoweredPipelineComposer.Compose(
            new LoweredPipelineComposition("rejected", [step], SandboxType.I32)));
        Assert.Contains(reason, rejected.Message, StringComparison.Ordinal);
    }

    // total = 0; for (i = 0; i < current; i++) { total = total + item; }
    private static LoweredPipelineStep SumOf(string total, Expression item, LoweredPipelineStepKind kind)
    {
        Statement[] prefix =
        [
            new AssignmentStatement(total, Number(0), Span),
            new ForRangeStatement(
                "i",
                Number(0),
                Current,
                [new AssignmentStatement(total, new BinaryExpression(Read(total), "+", item, Span), Span)],
                Span),
        ];
        return kind == LoweredPipelineStepKind.Projection
            ? Step(kind, prefix, Read(total))
            : Step(kind, prefix, new BinaryExpression(Read(total), ">", Number(40), Span));
    }

    private static LoweredPipelineStep Step(LoweredPipelineStepKind kind, Statement[] prefix, Expression value)
        => new(
            kind,
            "int",
            kind == LoweredPipelineStepKind.Projection ? "int" : "bool",
            [new Parameter("$dotboxd.current", SandboxType.I32)],
            prefix,
            value,
            [],
            []);

    private static VariableExpression Read(string name) => new(name, Span);

    private static LiteralExpression Number(int value) => new(SandboxValue.FromInt32(value), Span);
}
