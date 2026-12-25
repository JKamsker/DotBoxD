using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Policies;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Kernels.Sandbox.Values;
using DotBoxD.Kernels.Serialization.Json.Hosting;
using DotBoxD.Kernels.Tests._TestSupport;
using DotBoxD.Kernels.Validation;
using DotBoxD.Kernels.Validation.Model;

namespace DotBoxD.Kernels.Tests.Validation.Budget;

// Modules inside the size limits whose shape used to multiply the cost of preparing them.
[Collection(AllocationMeasurementCollection.Name)]
public sealed class ModulePreparationCostTests
{
    private const long ModestAllocation = 64L * 1024 * 1024;
    private static readonly SourceSpan Span = new(0, 0);

    [Fact]
    public async Task Hashing_escaped_text_does_not_build_it_in_memory()
    {
        // About 200 million characters of canonical form from less than 1 KB of JSON.
        var value = """{ "op": "eq", "left": { "string": "\\" }, "right": { "string": "\n" } }""";
        for (var level = 0; level < 23; level++)
        {
            value = $$"""{ "unary": "not", "operand": {{value}} }""";
        }

        using var host = SandboxTestHost.Create();
        var module = await host.ImportJsonAsync(
            $$"""{ "id": "escapes", "version": "1.0.0", "functions": [{ "id": "main", "visibility": "entrypoint", "parameters": [], "returnType": "Bool", "body": [{ "op": "return", "value": {{value}} }] }] }""");

        Assert.InRange(Allocated(() => Prepare(host, module)), 0, ModestAllocation);
    }

    [Fact]
    public void An_over_long_function_name_is_not_copied_for_every_parameter()
    {
        using var host = SandboxTestHost.Create();
        var parameters = Enumerable.Range(0, 5_000).Select(static i => new Parameter("p" + (i / 2), SandboxType.I32)).ToArray();
        var module = Module(new SandboxFunction(new string('n', 60_000), true, parameters, SandboxType.I32, [Return(Int(0))]));

        var allocated = Allocated(() =>
        {
            var failure = Assert.Throws<SandboxValidationException>(() => Prepare(host, module));
            Assert.Contains(failure.Diagnostics, static d => d.Code == "E-IR-ID");
        });

        Assert.InRange(allocated, 0, ModestAllocation);
    }

    [Fact]
    public void Locals_that_leave_many_nested_branches_are_merged_quickly()
    {
        IReadOnlyList<Statement> body = [.. Enumerable.Range(0, 25_000).Select(static i => (Statement)new AssignmentStatement("v" + i, Int(i), Span))];
        for (var level = 0; level < 490; level++)
        {
            body = [new IfStatement(True(), [Return(Int(0))], [new AssignmentStatement("l" + level, Int(1), Span), .. body], Span)];
        }

        using var host = SandboxTestHost.Create();
        var sum = new BinaryExpression(new VariableExpression("v24999", Span), "+", new VariableExpression("l0", Span), Span);
        var module = Module(EntryPoint([.. body, Return(sum)]));

        var elapsed = AdversarialInput.ProcessorTime(() => Prepare(host, module));

        // Under a second here; it took half a minute when every level looked up every local in every outer scope.
        Assert.InRange(elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(10));
    }

    [Fact]
    public void A_local_from_a_branch_keeps_its_type_after_the_branch()
    {
        using var host = SandboxTestHost.Create();
        var branch = new IfStatement(True(), [Return(Int(0))], [new AssignmentStatement("text", new LiteralExpression(SandboxValue.FromString("a"), Span), Span)], Span);

        var failure = Assert.Throws<SandboxValidationException>(() => Prepare(
            host, Module(EntryPoint([branch, new AssignmentStatement("text", Int(1), Span), Return(Int(0))]))));

        Assert.Contains(failure.Diagnostics, static d => d.Code == "E-LOCAL-TYPE");
    }

    [Theory]
    [InlineData(1_023, true)]
    [InlineData(1_024, false)]
    public void The_size_of_a_type_is_limited(int fields, bool accepted)
    {
        using var host = SandboxTestHost.Create();
        var values = Enumerable.Repeat(SandboxValue.FromInt32(1), fields).ToArray();
        var declared = SandboxType.Record([.. Enumerable.Repeat(SandboxType.I32, fields)]);
        var inferred = Module(EntryPoint([new AssignmentStatement("r", new LiteralExpression(new RecordValue(values), Span), Span), Return(Int(0))]));
        var parameter = Module(
            EntryPoint([Return(Int(0))]),
            new SandboxFunction("f", false, [new Parameter("p", declared)], SandboxType.I32, [Return(Int(0))]));

        foreach (var module in new[] { inferred, parameter })
        {
            if (accepted)
            {
                Prepare(host, module);
                continue;
            }

            var failure = Assert.Throws<SandboxValidationException>(() => Prepare(host, module));
            Assert.Equal("E-IR-LIMIT", Assert.Single(failure.Diagnostics).Code);
        }
    }

    [Fact]
    public void The_size_limit_covers_types_that_analysis_derives()
    {
        using var host = SandboxTestHost.Create();
        var record = new LiteralExpression(new RecordValue([.. Enumerable.Repeat(SandboxValue.FromInt32(1), 1_023)]), Span);
        var list = new CallExpression("list.of", [record], GenericType: null, Span);

        var failure = Assert.Throws<SandboxValidationException>(() => Prepare(
            host, Module(EntryPoint([new AssignmentStatement("r", list, Span), Return(Int(0))]))));

        Assert.Equal("E-IR-LIMIT", Assert.Single(failure.Diagnostics).Code);
    }

    // Entries are ordered by their text, so unlike the rest of the canonical form they are built in memory.
    [Theory]
    [InlineData(1, true)]
    [InlineData(3, false)]
    public void Map_entries_count_together_towards_a_limit(int maps, bool accepted)
    {
        var text = SandboxValue.FromString("\\");
        for (var level = 0; level < 21; level++)
        {
            text = new RecordValue([text]);
        }

        var map = new MapValue(new Dictionary<SandboxValue, SandboxValue> { [SandboxValue.FromInt32(1)] = text }, SandboxType.I32, text.Type);
        var literal = new ExpressionStatement(new LiteralExpression(map, Span), Span);
        var module = Module(EntryPoint([.. Enumerable.Repeat(literal, maps), Return(Int(0))]));

        var failure = Record.Exception(() => CanonicalModuleHasher.Hash(module));

        Assert.Equal(accepted, failure is null);
        if (!accepted)
        {
            Assert.Equal("E-IR-LIMIT", Assert.Single(Assert.IsType<SandboxValidationException>(failure).Diagnostics).Code);
        }
    }

    // Each step derives a type that repeats the one before, so one long name was copied thousands of times.
    [Theory]
    [InlineData(64, "E-TYPE-UNKNOWN")]
    [InlineData(65, "E-IR-LIMIT")]
    public void The_length_of_a_type_name_is_limited(int length, string code)
    {
        using var host = SandboxTestHost.Create();
        var parameter = new Parameter("p", SandboxType.Scalar(new string('T', length)));

        var failure = Assert.Throws<SandboxValidationException>(() => Prepare(
            host, Module(new SandboxFunction("main", true, [parameter], SandboxType.I32, [Return(Int(0))]))));

        Assert.Equal(code, failure.Diagnostics[0].Code);
    }

    // Hashing the name again in each scope compared it with 60 others there, 500 scopes deep: ten seconds.
    [Fact]
    public void Local_names_with_the_same_hash_are_looked_up_quickly()
    {
        const int levels = 500;
        const int locals = 60;
        var names = AdversarialInput.NamesWithOneDictionaryHash((levels * locals) + 1);
        var read = new VariableExpression(names[^1], Span);
        IReadOnlyList<Statement> body = [new ExpressionStatement(
            new CallExpression("list.of", [.. Enumerable.Repeat(read, 35_000)], null, Span), Span)];
        for (var level = 0; level < levels; level++)
        {
            var first = level * locals;
            body = [.. Enumerable.Range(first, locals).Select(i => new AssignmentStatement(names[i], read, Span)),
                new WhileStatement(True(), body, Span)];
        }

        var parameter = new Parameter(names[^1], SandboxType.I32);
        var module = Module(
            EntryPoint([Return(Int(0))]),
            new SandboxFunction("f", false, [parameter], SandboxType.I32, [.. body, Return(Int(0))]));
        using var host = SandboxTestHost.Create();

        var elapsed = AdversarialInput.ProcessorTime(() => Prepare(host, module));

        Assert.InRange(elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(5));
    }

    // Every use walked all 1,000 fields again: over ten seconds.
    [Fact]
    public void An_unknown_generic_type_is_not_walked_on_every_use()
    {
        using var host = SandboxTestHost.Create();
        var unknown = SandboxType.Record([.. Enumerable.Repeat(SandboxType.Scalar(new string('\u4e00', 64)), 1_000)]);
        var empty = new AssignmentStatement("x", new CallExpression("list.empty", [], unknown, Span), Span);
        Expression nested = new VariableExpression("x", Span);
        for (var level = 0; level < 6; level++)
        {
            nested = new CallExpression("list.of", [nested], null, Span);
        }

        var uses = Enumerable.Repeat<Statement>(new ExpressionStatement(nested, Span), 12_000);
        var module = Module(EntryPoint([empty, .. uses, Return(Int(0))]));
        SandboxValidationException? failure = null;

        var elapsed = AdversarialInput.ProcessorTime(
            () => failure = Assert.Throws<SandboxValidationException>(() => Prepare(host, module)));

        Assert.InRange(elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(5));
        Assert.Contains(failure!.Diagnostics, static d => d.Code == "E-TYPE-UNKNOWN");
    }

    // The result of each call was checked field by field, although it is the same type: about four seconds.
    [Fact]
    public void The_type_a_function_returns_is_checked_once()
    {
        var name = new string('T', 64);
        var policy = SandboxPolicyBuilder.Create().DeclareOpaqueIdType(name).Build();
        var type = SandboxType.Record([.. Enumerable.Repeat(SandboxType.Scalar(name), 1_020)]);
        var parameter = new Parameter("value", type);
        var function = new SandboxFunction("same", false, [parameter], type, [Return(new VariableExpression("value", Span))]);
        var value = new VariableExpression("value", Span);
        var calls = Enumerable.Repeat<Statement>(
            new ExpressionStatement(new CallExpression("same", [value], null, Span), Span), 30_000);
        var caller = new SandboxFunction("caller", false, [parameter], SandboxType.I32, [.. calls, Return(Int(0))]);
        var module = Module(EntryPoint([Return(Int(0))]), function, caller);
        using var host = SandboxTestHost.Create();

        var elapsed = AdversarialInput.ProcessorTime(
            () => host.PrepareAsync(module, policy).AsTask().GetAwaiter().GetResult());

        Assert.InRange(elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(1.5));
    }

    // The set of required capabilities took 15 seconds to build, and no token could stop it.
    [Fact]
    public void Capability_names_with_the_same_hash_are_collected_quickly()
    {
        var names = AdversarialInput.NamesWithOneFrozenHash(80_000);
        var module = Module(EntryPoint([Return(Int(0))])) with
        {
            Metadata = new Dictionary<string, string> { ["dotboxd.requiredCapabilities"] = string.Join(';', names) }
        };
        var bindings = new BindingRegistryBuilder().Build();
        ModuleValidationResult? result = null;

        var elapsed = AdversarialInput.ProcessorTime(() => result = new ModuleValidator().Validate(module, bindings));

        Assert.InRange(elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(5));
        Assert.Equal(names.ToHashSet(StringComparer.Ordinal).Count, result!.RequiredCapabilities.Count);
    }

    private static long Allocated(Action action)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        action();
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    private static void Prepare(SandboxHost host, SandboxModule module)
        => host.PrepareAsync(module, SandboxPolicyBuilder.Create().Build()).AsTask().GetAwaiter().GetResult();

    private static LiteralExpression Int(int value) => new(SandboxValue.FromInt32(value), Span);

    private static LiteralExpression True() => new(SandboxValue.FromBool(true), Span);

    private static ReturnStatement Return(Expression value) => new(value, Span);

    private static SandboxFunction EntryPoint(IReadOnlyList<Statement> body) => new("main", true, [], SandboxType.I32, body);

    private static SandboxModule Module(params SandboxFunction[] functions)
        => new("preparation-cost", SemVersion.One, SandboxLanguage.CurrentVersion, [], functions, new Dictionary<string, string>());
}
