using DotBoxD.Kernels.Sandbox;
using static DotBoxD.Kernels.Tests.Compiled.Regression.Performance.LoopFastPathParity.LoopFastPathParityHarness;

namespace DotBoxD.Kernels.Tests.Compiled.Regression.Performance.LoopFastPathParity;

/// <summary>
/// The verifier bounds the instructions between two fuel meters. An F64 loop that ends the body of an enclosing loop
/// must stay within that bound on the way out.
/// </summary>
public sealed class NestedF64LoopParityTests
{
    private const string Increment = """{ "op": "add", "left": { "var": "t" }, "right": { "f64": 1.5 } }""";
    private const string Floor = """{ "call": "math.floor", "args": [{ "var": "u" }] }""";
    private const string Sqrt = """{ "call": "math.sqrt", "args": [{ "var": "u" }] }""";

    [Theory]
    [InlineData(Increment, 2, 13.5)]
    [InlineData(Increment, 3, 40.5)]
    [InlineData(Floor, 2, 9.0)]
    [InlineData(Sqrt, 2, 3.0)]
    public async Task Trailing_nested_loop_compiles_and_matches(string value, int depth, double expected)
        => await AssertParityAsync(value, depth, SandboxValue.FromDouble(expected));

    [Fact]
    public async Task Empty_nested_intrinsic_loop_charges_no_host_calls()
    {
        var (interpreted, compiled) = await RunBothAsync(Module(Input, "F64", Body(Floor, 2)), SandboxValue.FromInt32(0));

        Assert.True(interpreted.Succeeded, interpreted.Error?.SafeMessage);
        Assert.True(compiled.Succeeded, compiled.Error?.SafeMessage);
        Assert.Equal(0, compiled.ResourceUsage.HostCalls);
        Assert.Equal(interpreted.ResourceUsage.LoopIterations, compiled.ResourceUsage.LoopIterations);
    }

    private const string Input = """{ "name": "n", "type": "I32" }""";

    private static async Task AssertParityAsync(string value, int depth, SandboxValue expected)
    {
        var (interpreted, compiled) = await RunBothAsync(Module(Input, "F64", Body(value, depth)), SandboxValue.FromInt32(3));

        Assert.True(interpreted.Succeeded, interpreted.Error?.SafeMessage);
        Assert.True(compiled.Succeeded, compiled.Error?.SafeMessage);
        Assert.Equal(expected, interpreted.Value);
        Assert.Equal(interpreted.Value, compiled.Value);
        Assert.Equal(interpreted.ResourceUsage.HostCalls, compiled.ResourceUsage.HostCalls);
        Assert.Equal(interpreted.ResourceUsage.LoopIterations, compiled.ResourceUsage.LoopIterations);
        AssertCompiledNeverChargesLess(interpreted, compiled);
    }

    private static string Body(string value, int depth)
    {
        var statement = $$"""{ "op": "set", "name": "t", "value": {{value}} }""";
        for (var level = 0; level < depth; level++)
        {
            statement = $$"""
                {
                  "op": "forRange", "local": "i{{level}}", "start": { "i32": 0 }, "end": { "var": "n" },
                  "body": [{{(level == 0 ? "" : """{ "op": "set", "name": "u", "value": { "f64": 9.0 } },""")}} {{statement}}]
                }
                """;
        }

        return $$"""
            { "op": "set", "name": "u", "value": { "f64": 9.0 } },
            { "op": "set", "name": "t", "value": { "f64": 0.0 } },
            {{statement}},
            { "op": "return", "value": { "var": "t" } }
            """;
    }
}
