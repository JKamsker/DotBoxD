using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Runtime.Bindings;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Kernels.Serialization.Json.Hosting;
using DotBoxD.Kernels.Tests._TestSupport;

namespace DotBoxD.Kernels.Tests.Compiled.Records;

/// <summary>
/// The stack planner's view of record-typed locals decides whether <c>record.get</c> is emitted as a typed read.
/// </summary>
public sealed class RecordLocalTypePlanningTests
{
    private static readonly SourceSpan Span = new(1, 1);

    [Fact]
    public async Task Fields_of_a_known_record_local_plan_scalar_locals_and_typed_reads()
    {
        var planner = await PlanAsync(CompiledRecordFieldReadParityTests.ScalarReadsModule);

        Assert.Equal(StackKind.I32, planner.LocalKind("x"));
        Assert.Equal(StackKind.I32, planner.LocalKind("y"));
        Assert.Equal(SandboxType.Bool, planner.Infer(Get("r", 1)));
        Assert.Equal(SandboxType.I64, planner.Infer(Get("r", 2)));
        Assert.Equal(SandboxType.F64, planner.Infer(Get("r", 3)));
        Assert.Equal(SandboxType.String, planner.Infer(Get("r", 4)));
        Assert.Null(planner.Infer(Get("r", 5)));
    }

    [Fact]
    public async Task A_name_with_conflicting_record_types_has_no_typed_reads()
    {
        var planner = await PlanAsync(CompiledRecordFieldReadParityTests.SiblingScopesModule);

        Assert.Equal(StackKind.Boxed, planner.LocalKind("v"));
        Assert.Null(planner.Infer(Get("v", 0)));
        // Planned from the first branch, where `v` really is Record<I32>; emitted through the boxed read.
        Assert.Equal(StackKind.I32, planner.LocalKind("w"));
    }

    private static async Task<LocalStackKindPlanner> PlanAsync(string moduleJson)
    {
        var host = SandboxTestHost.Create(compiler: true);
        var module = await host.ImportJsonAsync(moduleJson);
        IBindingCatalog bindings = new BindingRegistryBuilder().AddDefaultPureBindings().Build();
        return new LocalStackKindPlanner(
            module.Functions.Single(),
            bindings,
            new Dictionary<string, FunctionAnalysis>(StringComparer.Ordinal));
    }

    private static CallExpression Get(string record, int index)
        => new(
            "record.get",
            [new VariableExpression(record, Span), new LiteralExpression(SandboxValue.FromInt32(index), Span)],
            null,
            Span);
}
