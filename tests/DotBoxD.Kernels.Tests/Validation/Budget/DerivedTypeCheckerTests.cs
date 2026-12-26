using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Policies;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Kernels.Tests._TestSupport;
using DotBoxD.Kernels.Validation;

namespace DotBoxD.Kernels.Tests.Validation.Budget;

public sealed class DerivedTypeCheckerTests
{
    private static readonly SourceSpan Span = new(0, 0);

    [Fact]
    public void The_checker_agrees_with_walking_the_whole_type()
    {
        var random = new Random(1683);
        var checker = new DerivedTypeChecker();
        var types = new List<SandboxType> { SandboxType.I32, SandboxType.Scalar("System.IO.File"), SandboxType.Scalar("Brand") };
        var answers = new HashSet<(bool, bool)>();
        for (var i = 0; i < 20_000; i++)
        {
            // Mostly wraps recent types, so that nesting passes the limit; starts again often enough to stay varied.
            var argument = types[random.Next(random.Next(4) == 0 ? 0 : Math.Max(0, types.Count - 4), types.Count)];
            var type = random.Next(3) switch
            {
                0 => SandboxType.List(argument),
                1 => SandboxType.Record([.. Enumerable.Repeat(argument, random.Next(1, 40))]),
                _ => new SandboxType(random.Next(20) == 0 ? "System.Tuple" : "Record", [argument, types[random.Next(types.Count)]]),
            };

            var isTooLarge = TypeSize.IsTooLarge(type);
            Assert.Equal(isTooLarge, checker.IsTooLarge(type));
            if (isTooLarge)
            {
                types.RemoveRange(3, types.Count - 3);
                continue;
            }

            Assert.Equal(type.IsForbidden(), checker.IsForbidden(type));
            answers.Add((isTooLarge, type.IsForbidden()));
            types.Add(type);
        }

        Assert.Equal(2, answers.Count);
    }

    [Theory]
    [InlineData(1_023, false)]
    [InlineData(1_024, true)]
    public void Size_is_limited_to_1024_nodes(int fields, bool isTooLarge)
        => Assert.Equal(
            isTooLarge,
            new DerivedTypeChecker().IsTooLarge(SandboxType.Record([.. Enumerable.Repeat(SandboxType.I32, fields)])));

    [Theory]
    [InlineData(8, false)]
    [InlineData(9, true)]
    public void Nesting_is_limited_to_8_levels(int levels, bool isForbidden)
        => Assert.Equal(isForbidden, new DerivedTypeChecker().IsForbidden(Nested(SandboxType.I32, levels)));

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void Forbidden_names_are_found_at_any_level(int levels)
        => Assert.True(new DerivedTypeChecker().IsForbidden(Nested(SandboxType.Scalar("System.IO.File"), levels)));

    [Theory]
    [InlineData(8, true)]
    [InlineData(9, false)]
    public async Task Analysis_applies_the_limits_to_the_results_of_calls(int levels, bool accepted)
    {
        Expression value = new LiteralExpression(SandboxValue.FromInt32(1), Span);
        for (var level = 0; level < levels; level++)
        {
            value = new CallExpression("list.of", [value], null, Span);
        }

        var module = new SandboxModule(
            "derived-types",
            SemVersion.One,
            SandboxLanguage.CurrentVersion,
            [],
            [new SandboxFunction("main", true, [], SandboxType.I32, [
                new ExpressionStatement(value, Span),
                new ReturnStatement(new LiteralExpression(SandboxValue.FromInt32(0), Span), Span)])],
            new Dictionary<string, string>());
        using var host = SandboxTestHost.Create();

        var failure = await Record.ExceptionAsync(async () => await host.PrepareAsync(module, SandboxPolicyBuilder.Create().Build()));

        Assert.Equal(accepted, failure is null);
    }

    private static SandboxType Nested(SandboxType type, int levels)
    {
        for (var level = 0; level < levels; level++)
        {
            type = SandboxType.List(type);
        }

        return type;
    }
}
