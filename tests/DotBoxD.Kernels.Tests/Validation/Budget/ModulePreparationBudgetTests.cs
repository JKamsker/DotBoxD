using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Policies;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Kernels.Sandbox.Values;
using DotBoxD.Kernels.Serialization.Json.Hosting;
using DotBoxD.Kernels.Tests._TestSupport;

namespace DotBoxD.Kernels.Tests.Validation.Budget;

// JSON import bounds the size and nesting of what it reads. A module built in memory skips that, and no fuel applies
// before a plan exists, so preparation has to bound the module itself.
public sealed class ModulePreparationBudgetTests
{
    private const int DeepNesting = 100_000;
    private const int SmallStack = 512 * 1024;
    private static readonly SourceSpan Span = new(0, 0);

    public static TheoryData<string> DeepShapes => new("unary", "binary", "call", "if", "while", "for", "literal", "literal type", "return type");

    // Before the limit existed each of these ended the test process with a stack overflow.
    [Theory]
    [MemberData(nameof(DeepShapes))]
    public void Deeply_nested_modules_are_refused_without_overflowing_the_stack(string shape)
    {
        var module = Deep(shape, DeepNesting);

        var diagnostic = Assert.Single(Refused(module).Diagnostics);

        Assert.Equal("E-IR-DEPTH", diagnostic.Code);
    }

    // 64 levels in which both operands are the same node: 64 objects, but 2^64 nodes to every walk.
    [Theory]
    [InlineData("expression")]
    [InlineData("statement")]
    [InlineData("literal")]
    [InlineData("type")]
    public void Shared_nodes_count_every_time_they_are_reached(string shape)
    {
        var module = shape switch
        {
            "expression" => Module(Nested(Int(1), 64, static node => new BinaryExpression(node, "+", node, Span))),
            "statement" => Module([Nested<Statement>(
                new ExpressionStatement(Int(1), Span),
                64,
                static node => new IfStatement(new LiteralExpression(SandboxValue.FromBool(true), Span), [node], [node], Span))]),
            "literal" => Module(new LiteralExpression(
                Nested<SandboxValue>(SandboxValue.FromInt32(1), 64, static node => new RecordValue([node, node])), Span)),
            _ => Module(new CallExpression(
                "list.empty", [], Nested(SandboxType.I32, 64, static node => SandboxType.Record([node, node])), Span)),
        };

        var diagnostic = Assert.Single(Refused(module).Diagnostics);

        Assert.Equal("E-IR-LIMIT", diagnostic.Code);
    }

    [Fact]
    public void Very_wide_modules_are_refused()
    {
        var statement = new ExpressionStatement(Int(1), Span);

        var diagnostic = Assert.Single(Refused(Module(Enumerable.Repeat<Statement>(statement, 200_000).ToArray())).Diagnostics);

        Assert.Equal("E-IR-LIMIT", diagnostic.Code);
    }

    [Fact]
    public void Text_counts_every_time_it_is_reached()
    {
        var literal = new LiteralExpression(SandboxValue.FromString(new string('a', 60_000)), Span);
        var statement = new ExpressionStatement(literal, Span);

        var diagnostic = Assert.Single(Refused(Module(Enumerable.Repeat<Statement>(statement, 1_000).ToArray())).Diagnostics);

        Assert.Equal("E-IR-LIMIT", diagnostic.Code);
        Assert.Contains("text", diagnostic.Message, StringComparison.Ordinal);
    }

    // The canonical form escapes each nested expression again, so a backslash doubles on every level. This module
    // passes JSON import, and hashing it used to need more than 2^50 characters.
    [Fact]
    public async Task Escaped_text_cannot_grow_the_canonical_form_without_limit()
    {
        var value = """{ "op": "eq", "left": { "string": "\\" }, "right": { "string": "\\" } }""";
        for (var level = 0; level < 50; level++)
        {
            value = $$"""{ "unary": "not", "operand": {{value}} }""";
        }

        using var host = SandboxTestHost.Create();
        var module = await host.ImportJsonAsync(
            $$"""{ "id": "escapes", "version": "1.0.0", "functions": [{ "id": "main", "visibility": "entrypoint", "parameters": [], "returnType": "Bool", "body": [{ "op": "return", "value": {{value}} }] }] }""");

        var diagnostic = Assert.Single(Refused(module).Diagnostics);

        Assert.Equal("E-IR-LIMIT", diagnostic.Code);
    }

    // Past 63 levels the length would no longer fit the counter, so it has to be checked on every level.
    [Theory]
    [InlineData(64)]
    [InlineData(100)]
    [InlineData(300)]
    public void Escaped_text_is_refused_at_any_depth(int levels)
    {
        var text = new LiteralExpression(SandboxValue.FromString("\\"), Span);
        Expression isEqual = new BinaryExpression(text, "==", text, Span);
        var value = Nested(isEqual, levels, static inner => new UnaryExpression("!", inner, Span));

        var diagnostic = Assert.Single(Refused(Module(value)).Diagnostics);

        Assert.Equal("E-IR-LIMIT", diagnostic.Code);
    }

    [Theory]
    [InlineData("unary")]
    [InlineData("binary")]
    [InlineData("if")]
    public async Task Nesting_below_the_limit_is_prepared(string shape)
    {
        using var host = SandboxTestHost.Create();

        var plan = await host.PrepareAsync(Deep(shape, 400), SandboxPolicyBuilder.Create().Build());

        Assert.NotEmpty(plan.ModuleHash);
    }

    // A return statement is level 1 and the innermost literal's value is one level below the literal.
    [Theory]
    [InlineData(509, true)]
    [InlineData(510, false)]
    public async Task The_nesting_limit_is_512_levels(int operators, bool accepted)
    {
        using var host = SandboxTestHost.Create();
        var module = Deep("unary", operators);

        var failure = await Record.ExceptionAsync(async () => await host.PrepareAsync(module, SandboxPolicyBuilder.Create().Build()));

        Assert.Equal(accepted, failure is null);
    }

    [Fact]
    public async Task Large_modules_below_the_limit_are_prepared()
    {
        using var host = SandboxTestHost.Create();
        var statements = Enumerable.Range(0, 30_000)
            .Select(static i => (Statement)new ExpressionStatement(Int(i), Span))
            .ToArray();

        var plan = await host.PrepareAsync(Module(statements), SandboxPolicyBuilder.Create().Build());

        Assert.NotEmpty(plan.ModuleHash);
    }

    private static SandboxValidationException Refused(SandboxModule module)
    {
        Exception? failure = null;
        var thread = new Thread(
            () =>
            {
                using var host = SandboxTestHost.Create();
                failure = Record.Exception(() =>
                    host.PrepareAsync(module, SandboxPolicyBuilder.Create().Build()).AsTask().GetAwaiter().GetResult());
            },
            SmallStack)
        { IsBackground = true };
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "preparation did not finish");
        return Assert.IsType<SandboxValidationException>(failure);
    }

    private static SandboxModule Deep(string shape, int levels) => shape switch
    {
        "unary" => Module(Nested(Int(1), levels, static inner => new UnaryExpression("-", inner, Span))),
        "binary" => Module(Nested(Int(1), levels, static inner => new BinaryExpression(inner, "+", Int(1), Span))),
        "call" => Module(Nested(Int(1), levels, static inner => new CallExpression("list.of", [inner], null, Span))),
        "if" => Module([Nested<Statement>(new ExpressionStatement(Int(1), Span), levels, static inner => new IfStatement(True(), [inner], [], Span))]),
        "while" => Module([Nested<Statement>(new BreakStatement(Span), levels, static inner => new WhileStatement(True(), [inner], Span))]),
        "for" => Module([Nested<Statement>(new BreakStatement(Span), levels, static inner => new ForRangeStatement("i", Int(0), Int(1), [inner], Span))]),
        "literal" => Module(new LiteralExpression(
            Nested<SandboxValue>(SandboxValue.FromInt32(1), levels, static inner => new RecordValue([inner])), Span)),
        "literal type" => Module(new LiteralExpression(new ListValue([], Nested(SandboxType.I32, levels, SandboxType.List)), Span)),
        "return type" => Module([], Nested(SandboxType.I32, levels, SandboxType.List)),
        _ => throw new ArgumentOutOfRangeException(nameof(shape)),
    };

    private static T Nested<T>(T node, int levels, Func<T, T> wrap)
    {
        for (var level = 0; level < levels; level++)
        {
            node = wrap(node);
        }

        return node;
    }

    private static Expression Int(int value) => new LiteralExpression(SandboxValue.FromInt32(value), Span);

    private static LiteralExpression True() => new(SandboxValue.FromBool(true), Span);

    private static SandboxModule Module(Expression value) => Module([new ExpressionStatement(value, Span)]);

    private static SandboxModule Module(IReadOnlyList<Statement> statements, SandboxType? returnType = null)
        => new(
            "preparation-budget",
            SemVersion.One,
            SandboxLanguage.CurrentVersion,
            [],
            [new SandboxFunction("main", IsEntrypoint: true, [], returnType ?? SandboxType.I32, [.. statements, new ReturnStatement(Int(0), Span)])],
            new Dictionary<string, string>());
}
