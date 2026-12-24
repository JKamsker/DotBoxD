using DotBoxD.Kernels.Policies;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Kernels.Serialization.Json.Hosting;
using DotBoxD.Kernels.Tests._TestSupport;

namespace DotBoxD.Kernels.Tests.Compiled.Records;

/// <summary>
/// Typed <c>record.get</c> reads keep scalar fields (and the locals computed from them) unboxed in compiled code.
/// The result, the fuel charged and the failure codes must stay exactly those of the interpreter.
/// </summary>
public sealed class CompiledRecordFieldReadParityTests
{
    // Compiled runs charge a fixed amount the interpreter does not: the scalar return-value type check (1) plus the
    // entrypoint's record-parameter validation. Both predate typed field reads, and this delta is the same with
    // the boxed record.get path (measured on the parent commit), so typed reads add or skip no fuel.
    private const long CompiledFuelDelta = 6;

    [Theory]
    [InlineData(7, true, 20L, 1.5)]
    [InlineData(-3, false, 4L, 0.25)]
    [InlineData(100_000, true, 11L, 3.0)]
    public async Task Scalar_field_reads_match_interpreter_value_and_fuel(int i32, bool flag, long i64, double f64)
    {
        var input = Record(i32, flag, i64, f64);

        var (interpreted, compiled) = await RunBothAsync(ScalarReadsModule, input);

        Assert.True(interpreted.Succeeded, interpreted.Error?.SafeMessage);
        Assert.True(compiled.Succeeded, compiled.Error?.SafeMessage);
        Assert.Equal(ExecutionMode.Compiled, compiled.ActualMode);
        Assert.Equal(((I32Value)interpreted.Value!).Value, ((I32Value)compiled.Value!).Value);
        Assert.Equal(CompiledFuelDelta, compiled.ResourceUsage.FuelUsed - interpreted.ResourceUsage.FuelUsed);
    }

    [Fact]
    public async Task Overflow_on_a_typed_field_read_fails_like_the_interpreter()
    {
        var input = Record(int.MaxValue, flag: false, i64: 0, f64: 0);

        var (interpreted, compiled) = await RunBothAsync(ScalarReadsModule, input);

        Assert.False(interpreted.Succeeded);
        Assert.False(compiled.Succeeded);
        Assert.Equal(ExecutionMode.Compiled, compiled.ActualMode);
        Assert.Equal(interpreted.Error!.Code, compiled.Error!.Code);
    }

    [Theory]
    [InlineData(true, 42)]
    [InlineData(false, 5)]
    public async Task A_local_holding_different_record_types_in_sibling_branches_stays_correct(bool pickNumber, int expected)
    {
        var number = SandboxValue.FromRecord([SandboxValue.FromInt32(41)]);
        var text = SandboxValue.FromRecord([SandboxValue.FromString("hello")]);
        var input = SandboxValue.FromRecord([SandboxValue.FromBool(pickNumber), number, text]);

        var (interpreted, compiled) = await RunBothAsync(SiblingScopesModule, input);

        Assert.True(interpreted.Succeeded, interpreted.Error?.SafeMessage);
        Assert.True(compiled.Succeeded, compiled.Error?.SafeMessage);
        Assert.Equal(ExecutionMode.Compiled, compiled.ActualMode);
        Assert.Equal(expected, ((I32Value)interpreted.Value!).Value);
        Assert.Equal(expected, ((I32Value)compiled.Value!).Value);
        Assert.Equal(CompiledFuelDelta, compiled.ResourceUsage.FuelUsed - interpreted.ResourceUsage.FuelUsed);
    }

    private static SandboxValue Record(int i32, bool flag, long i64, double f64)
        => SandboxValue.FromRecord(
        [
            SandboxValue.FromInt32(i32),
            SandboxValue.FromBool(flag),
            SandboxValue.FromInt64(i64),
            SandboxValue.FromDouble(f64),
            SandboxValue.FromString("id")
        ]);

    private static async Task<(SandboxExecutionResult Interpreted, SandboxExecutionResult Compiled)> RunBothAsync(
        string moduleJson,
        SandboxValue input)
    {
        var host = SandboxTestHost.Create(compiler: true);
        var module = await host.ImportJsonAsync(moduleJson);
        var plan = await host.PrepareAsync(module, SandboxPolicyBuilder.Create().WithFuel(10_000).Build());
        var interpreted = await host.ExecuteAsync(plan, "main", input, Options(ExecutionMode.Interpreted));
        var compiled = await host.ExecuteAsync(plan, "main", input, Options(ExecutionMode.Compiled));
        return (interpreted, compiled);
    }

    private static SandboxExecutionOptions Options(ExecutionMode mode)
        => new() { Mode = mode, AllowFallbackToInterpreter = false };

    private static string Get(string record, int index)
        => $$"""{ "call": "record.get", "args": [ { "var": "{{record}}" }, { "i32": {{index}} } ] }""";

    // x and y become I32 locals fed straight from typed reads; the Bool, I64 and F64 fields drive branches.
    internal static string ScalarReadsModule => $$"""
        {
          "id": "compiled-record-field-reads",
          "version": "1.0.0",
          "functions": [
            {
              "id": "main",
              "visibility": "entrypoint",
              "parameters": [ { "name": "input", "type": {{SampleJson}} } ],
              "returnType": "I32",
              "body": [
                { "op": "set", "name": "r", "value": { "var": "input" } },
                { "op": "set", "name": "x", "value": {{Get("r", 0)}} },
                { "op": "set", "name": "y", "value": { "op": "sub", "left": { "op": "mul", "left": { "var": "x" }, "right": { "i32": 3 } }, "right": {{Get("r", 0)}} } },
                { "op": "if", "condition": {{Get("r", 1)}}, "then": [ { "op": "set", "name": "y", "value": { "op": "add", "left": { "var": "y" }, "right": { "i32": 1 } } } ], "else": [] },
                { "op": "if", "condition": { "op": "gt", "left": {{Get("r", 2)}}, "right": { "i64": 10 } }, "then": [ { "op": "set", "name": "y", "value": { "op": "add", "left": { "var": "y" }, "right": { "i32": 100 } } } ], "else": [] },
                { "op": "if", "condition": { "op": "lt", "left": { "op": "mul", "left": {{Get("r", 3)}}, "right": { "f64": 2.0 } }, "right": { "f64": 1.0 } }, "then": [ { "op": "set", "name": "y", "value": { "op": "sub", "left": { "var": "y" }, "right": { "i32": 1000 } } } ], "else": [] },
                { "op": "if", "condition": { "op": "lt", "left": {{Get("r", 0)}}, "right": { "var": "x" } }, "then": [ { "op": "set", "name": "y", "value": { "i32": 0 } } ], "else": [] },
                { "op": "return", "value": { "op": "add", "left": { "var": "y" }, "right": {{Get("r", 0)}} } }
              ]
            }
          ]
        }
        """;

    // `v` is Record<I32> in one branch and Record<String> in the other, so the compiler must forget its record type;
    // `w` was still planned as an I32 local from the first branch and must be read through the boxed fallback.
    internal static string SiblingScopesModule => $$"""
        {
          "id": "compiled-record-sibling-scopes",
          "version": "1.0.0",
          "functions": [
            {
              "id": "main",
              "visibility": "entrypoint",
              "parameters": [ { "name": "input", "type": { "name": "Record", "arguments": [ "Bool", { "name": "Record", "arguments": [ "I32" ] }, { "name": "Record", "arguments": [ "String" ] } ] } } ],
              "returnType": "I32",
              "body": [
                {
                  "op": "if",
                  "condition": {{Get("input", 0)}},
                  "then": [
                    { "op": "set", "name": "v", "value": {{Get("input", 1)}} },
                    { "op": "set", "name": "w", "value": {{Get("v", 0)}} },
                    { "op": "return", "value": { "op": "add", "left": { "var": "w" }, "right": { "i32": 1 } } }
                  ],
                  "else": [
                    { "op": "set", "name": "v", "value": {{Get("input", 2)}} },
                    { "op": "set", "name": "s", "value": {{Get("v", 0)}} },
                    { "op": "return", "value": { "call": "string.length", "args": [ { "var": "s" } ] } }
                  ]
                }
              ]
            }
          ]
        }
        """;

    private static string SampleJson => """{ "name": "Record", "arguments": [ "I32", "Bool", "I64", "F64", "String" ] }""";
}
