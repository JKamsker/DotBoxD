using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Plugins;
using DotBoxD.Plugins.Indexing;

namespace DotBoxD.Kernels.Tests.Plugins.Indexing;

public sealed class TrustedIndexPredicateExtractorTests
{
    private static readonly SourceSpan Span = new(1, 1);

    private sealed record NestedDamage(int Amount, string Kind);

    private sealed record NestedDamageEvent(NestedDamage Damage);

    private class DamageBase
    {
        public int Level { get; init; }
    }

    private sealed class InheritedDamage : DamageBase
    {
        public int Secret { get; init; }
    }

    private sealed record InheritedDamageEvent(InheritedDamage Damage);

    [Fact]
    public void Extract_stops_after_assignment_to_event_backed_parameter()
    {
        var package = Package(
        [
            new AssignmentStatement("e_Damage", Int(0), Span),
            new ReturnStatement(DamageAtLeastFive(), Span)
        ]);

        var predicates = TrustedIndexPredicateExtractor.Extract(package, EventParameters());

        Assert.Empty(predicates);
    }

    [Fact]
    public void Extract_continues_after_assignment_to_non_event_local()
    {
        var package = Package(
        [
            new AssignmentStatement("scratch", Int(0), Span),
            new ReturnStatement(DamageAtLeastFive(), Span)
        ]);

        var predicate = Assert.Single(TrustedIndexPredicateExtractor.Extract(package, EventParameters()));

        Assert.Equal("Damage", predicate.Path);
        Assert.Equal(IndexPredicateOperator.GreaterThanOrEqual, predicate.Operator);
        Assert.Equal(5, predicate.Value);
        Assert.Equal("int", predicate.ValueType);
    }

    [Fact]
    public void Extract_counts_inherited_members_like_the_marshaller()
    {
        Parameter[] parameters = [new("e_Damage", SandboxType.Record([SandboxType.I32, SandboxType.I32]))];
        var package = Package(
        [
            new ReturnStatement(
                new BinaryExpression(RecordGet(new VariableExpression("e_Damage", Span), 0), ">=", Int(5), Span),
                Span)
        ],
            parameters);

        var predicate = Assert.Single(TrustedIndexPredicateExtractor.Extract<InheritedDamageEvent>(package, parameters));

        Assert.Equal("Damage.Level", predicate.Path);
    }

    [Fact]
    public void Extract_resolves_record_get_to_dotted_event_path()
    {
        var parameters = NestedEventParameters();
        var package = Package(
        [
            new ReturnStatement(
                new BinaryExpression(RecordGet(new VariableExpression("e_Damage", Span), 0), ">=", Int(5), Span),
                Span)
        ],
            parameters);

        var predicate = Assert.Single(TrustedIndexPredicateExtractor.Extract<NestedDamageEvent>(package, parameters));

        Assert.Equal("Damage.Amount", predicate.Path);
        Assert.Equal(IndexPredicateOperator.GreaterThanOrEqual, predicate.Operator);
        Assert.Equal(5, predicate.Value);
        Assert.Equal("int", predicate.ValueType);
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    public void Extract_ignores_string_equals_defined_by_the_module(bool moduleDefinesIt, int expected)
    {
        IReadOnlyList<Parameter> parameters = [new("e_Kind", SandboxType.String)];
        var kindIsA = new CallExpression(
            "string.equals",
            [new VariableExpression("e_Kind", Span), new LiteralExpression(SandboxValue.FromString("a"), Span)],
            null,
            Span);
        SandboxFunction[] extra = moduleDefinesIt
            ? [new SandboxFunction(
                "string.equals",
                IsEntrypoint: false,
                [new("a", SandboxType.String), new("b", SandboxType.String)],
                SandboxType.Bool,
                [new ReturnStatement(new LiteralExpression(SandboxValue.FromBool(true), Span), Span)])]
            : [];

        var predicates = TrustedIndexPredicateExtractor.Extract(
            Package([new ReturnStatement(kindIsA, Span)], parameters, extra),
            parameters);

        Assert.Equal(expected, predicates.Count);
    }

    private static IReadOnlyList<Parameter> EventParameters()
        => [new("e_Damage", SandboxType.I32)];

    private static IReadOnlyList<Parameter> NestedEventParameters()
        => [new("e_Damage", SandboxType.Record([SandboxType.I32, SandboxType.String]))];

    private static Expression DamageAtLeastFive()
        => new BinaryExpression(
            new VariableExpression("e_Damage", Span),
            ">=",
            Int(5),
            Span);

    private static CallExpression RecordGet(Expression record, int index)
        => new("record.get", [record, Int(index)], null, Span);

    private static LiteralExpression Int(int value)
        => new(SandboxValue.FromInt32(value), Span);

    private static PluginPackage Package(
        IReadOnlyList<Statement> shouldHandleBody,
        IReadOnlyList<Parameter>? parameters = null,
        params SandboxFunction[] extraFunctions)
    {
        parameters ??= EventParameters();
        var shouldHandle = new SandboxFunction(
            "should",
            IsEntrypoint: true,
            parameters,
            SandboxType.Bool,
            shouldHandleBody);
        var handle = new SandboxFunction(
            "handle",
            IsEntrypoint: true,
            parameters,
            SandboxType.Unit,
            [new ReturnStatement(new LiteralExpression(SandboxValue.Unit, Span), Span)]);

        var module = new SandboxModule(
            "test.index",
            SemVersion.One,
            SemVersion.One,
            [],
            [shouldHandle, handle, .. extraFunctions],
            new Dictionary<string, string>());
        var manifest = new PluginManifest(
            "test.index",
            "DotBoxD.Abstractions.IEventKernel<TestEvent>",
            ExecutionMode.Interpreted,
            [],
            [],
            [new HookSubscriptionManifest("TestEvent", "IndexKernel")]);

        return PluginPackage.Create(manifest, module, new KernelEntrypoints("should", "handle"));
    }
}
