namespace DotBoxD.Kernels.Tests.PluginAnalyzer.Core;

public sealed class EnumerableOperatorCoverageTests
{
    // One result pulls a bounded number of source items, so these are no worse than the foreach a kernel may write.
    private static readonly string[] StreamingOperators =
    [
        "Append", "AsEnumerable", "Cast", "DefaultIfEmpty", "Empty", "Index", "InfiniteSequence", "Prepend",
        "Range", "Repeat", "Select", "Sequence", "Take", "TakeWhile", "TryGetNonEnumeratedCount", "Zip"
    ];

    [Theory]
    [InlineData("MinBy", "Enumerable.MinBy(Retained, static value => value) > 0")]
    [InlineData("MinBy", "Retained.MinBy(static value => value) > 0")]
    [InlineData("MinBy", "Retained.MinBy(static value => value, null) > 0")]
    [InlineData("Distinct", "Enumerable.Distinct(Retained).GetEnumerator().MoveNext()")]
    [InlineData("Distinct", "Retained.Distinct().GetEnumerator().MoveNext()")]
    [InlineData("Distinct", "Retained.Distinct(null).GetEnumerator().MoveNext()")]
    [InlineData("Take", "Enumerable.Take(Retained, 5..).GetEnumerator().MoveNext()")]
    [InlineData("Take", "Retained.Take(^1..).GetEnumerator().MoveNext()")]
    [InlineData("ThenBy", "Sorted.ThenBy(static value => value).GetEnumerator().MoveNext()")]
    [InlineData("ThenByDescending", "Sorted.ThenByDescending(static value => value).GetEnumerator().MoveNext()")]
    public async Task Reports_operators_that_scan_or_buffer_a_retained_source(string name, string expression)
    {
        var diagnostic = Assert.Single(await ForbiddenApiDiagnosticsAsync(expression));

        Assert.Contains("'System.Linq.Enumerable." + name + "'", diagnostic, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("MinBy", "Func<IEnumerable<int>, Func<int, int>, int> scan = Enumerable.MinBy;")]
    [InlineData("Distinct", "Func<IEnumerable<int>, IEnumerable<int>> scan = Enumerable.Distinct;")]
    [InlineData("Take", "Func<IEnumerable<int>, Range, IEnumerable<int>> scan = Enumerable.Take;")]
    public async Task Reports_method_groups_of_scanning_operators(string name, string declaration)
    {
        var diagnostic = Assert.Single(await ForbiddenApiDiagnosticsAsync("scan is not null", declaration));

        Assert.Contains("'System.Linq.Enumerable." + name + "'", diagnostic, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("private readonly bool Found = Enumerable.Range(0, 9).Distinct().Any();", "Found")]
    [InlineData("private static bool Find(List<int> values) => values.MinBy(static value => value) > 0;", "Find(Retained)")]
    public async Task Reports_scanning_operators_in_initializers_and_helpers(string member, string expression)
    {
        var name = member.Contains("MinBy", StringComparison.Ordinal) ? "MinBy" : "Distinct";

        Assert.Contains(
            await ForbiddenApiDiagnosticsAsync(expression, member: member),
            message => message.Contains("'System.Linq.Enumerable." + name + "'", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Retained.Take(3).GetEnumerator().MoveNext()")]
    [InlineData("Retained.TakeWhile(static value => value > 0).GetEnumerator().MoveNext()")]
    [InlineData("Retained.Select(static value => value + 1).GetEnumerator().MoveNext()")]
    [InlineData("Retained.Append(1).GetEnumerator().MoveNext()")]
    [InlineData("Retained.Zip(Retained).GetEnumerator().MoveNext()")]
    [InlineData("Retained.DefaultIfEmpty().GetEnumerator().MoveNext()")]
    public async Task Does_not_report_operators_that_pull_a_bounded_number_of_items_per_result(string expression)
        => Assert.Empty(await ForbiddenApiDiagnosticsAsync(expression));

    [Fact]
    public async Task Every_runtime_enumerable_operator_is_reported_unless_it_streams()
    {
        var names = typeof(Enumerable).GetMethods()
            .Where(static method => method.IsStatic)
            .Select(static method => method.Name)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();
        var unclassified = names.Where(static name => !Invocations.ContainsKey(name)).ToArray();
        Assert.True(
            unclassified.Length == 0,
            "Classify these in EnumerableOperatorMatrix and add a call below: " + string.Join(", ", unclassified));
        var statements = string.Join(Environment.NewLine, names.Select(static name => Invocations[name]));

        var reported = await ForbiddenApiDiagnosticsAsync("true", statements);

        var silent = names.Where(name => !reported.Any(message =>
            message.Contains("'System.Linq.Enumerable." + name + "'", StringComparison.Ordinal)));
        Assert.Equal(StreamingOperators, silent);
    }

    // A new runtime operator has no entry here, so the coverage test fails until someone classifies it.
    private static readonly Dictionary<string, string> Invocations = new(StringComparer.Ordinal)
    {
        ["Aggregate"] = "_ = Retained.Aggregate(static (left, right) => left + right);",
        ["AggregateBy"] = "_ = Retained.AggregateBy(static value => value, 0, static (sum, value) => sum + value);",
        ["All"] = "_ = Retained.All(static value => value > 0);",
        ["Any"] = "_ = Retained.Any(static value => value > 0);",
        ["Append"] = "_ = Retained.Append(1);",
        ["AsEnumerable"] = "_ = Retained.AsEnumerable();",
        ["Average"] = "_ = Retained.Average();",
        ["Cast"] = "_ = Retained.Cast<object>();",
        ["Chunk"] = "_ = Retained.Chunk(2);",
        ["Concat"] = "_ = Retained.Concat(Retained);",
        ["Contains"] = "_ = Enumerable.Contains(Retained, 1);",
        ["Count"] = "_ = Retained.Count(static value => value > 0);",
        ["CountBy"] = "_ = Retained.CountBy(static value => value);",
        ["DefaultIfEmpty"] = "_ = Retained.DefaultIfEmpty();",
        ["Distinct"] = "_ = Retained.Distinct();",
        ["DistinctBy"] = "_ = Retained.DistinctBy(static value => value);",
        ["ElementAt"] = "_ = Retained.ElementAt(1);",
        ["ElementAtOrDefault"] = "_ = Retained.ElementAtOrDefault(1);",
        ["Empty"] = "_ = Enumerable.Empty<int>();",
        ["Except"] = "_ = Retained.Except(Retained);",
        ["ExceptBy"] = "_ = Retained.ExceptBy(Retained, static value => value);",
        ["First"] = "_ = Retained.First(static value => value > 0);",
        ["FirstOrDefault"] = "_ = Retained.FirstOrDefault(static value => value > 0);",
        ["GroupBy"] = "_ = Retained.GroupBy(static value => value);",
        ["GroupJoin"] = "_ = Retained.GroupJoin(Retained, static o => o, static i => i, static (o, i) => o);",
        ["Index"] = "_ = Retained.Index();",
        ["InfiniteSequence"] = "_ = Enumerable.InfiniteSequence(0, 1);",
        ["Intersect"] = "_ = Retained.Intersect(Retained);",
        ["IntersectBy"] = "_ = Retained.IntersectBy(Retained, static value => value);",
        ["Join"] = "_ = Retained.Join(Retained, static o => o, static i => i, static (o, i) => o);",
        ["Last"] = "_ = Retained.Last(static value => value > 0);",
        ["LastOrDefault"] = "_ = Retained.LastOrDefault(static value => value > 0);",
        ["LeftJoin"] = "_ = Retained.LeftJoin(Retained, static o => o, static i => i, static (o, i) => o);",
        ["LongCount"] = "_ = Retained.LongCount();",
        ["Max"] = "_ = Retained.Max();",
        ["MaxBy"] = "_ = Retained.MaxBy(static value => value);",
        ["Min"] = "_ = Retained.Min();",
        ["MinBy"] = "_ = Retained.MinBy(static value => value);",
        ["OfType"] = "_ = Retained.OfType<int>();",
        ["Order"] = "_ = Retained.Order();",
        ["OrderBy"] = "_ = Retained.OrderBy(static value => value);",
        ["OrderByDescending"] = "_ = Retained.OrderByDescending(static value => value);",
        ["OrderDescending"] = "_ = Retained.OrderDescending();",
        ["Prepend"] = "_ = Retained.Prepend(1);",
        ["Range"] = "_ = Enumerable.Range(0, 1);",
        ["Repeat"] = "_ = Enumerable.Repeat(0, 1);",
        ["Reverse"] = "_ = Enumerable.Reverse(Retained);",
        ["RightJoin"] = "_ = Retained.RightJoin(Retained, static o => o, static i => i, static (o, i) => i);",
        ["Select"] = "_ = Retained.Select(static value => value);",
        ["SelectMany"] = "_ = Retained.SelectMany(static value => new[] { value });",
        ["Sequence"] = "_ = Enumerable.Sequence(0, 1, 1);",
        ["SequenceEqual"] = "_ = Retained.SequenceEqual(Retained);",
        ["Shuffle"] = "_ = Retained.Shuffle();",
        ["Single"] = "_ = Retained.Single(static value => value > 0);",
        ["SingleOrDefault"] = "_ = Retained.SingleOrDefault(static value => value > 0);",
        ["Skip"] = "_ = Retained.Skip(1);",
        ["SkipLast"] = "_ = Retained.SkipLast(1);",
        ["SkipWhile"] = "_ = Retained.SkipWhile(static value => value > 0);",
        ["Sum"] = "_ = Retained.Sum();",
        ["Take"] = "_ = Retained.Take(1);",
        ["TakeLast"] = "_ = Retained.TakeLast(1);",
        ["TakeWhile"] = "_ = Retained.TakeWhile(static value => value > 0);",
        ["ThenBy"] = "_ = Sorted.ThenBy(static value => value);",
        ["ThenByDescending"] = "_ = Sorted.ThenByDescending(static value => value);",
        ["ToArray"] = "_ = Enumerable.ToArray(Retained);",
        ["ToDictionary"] = "_ = Retained.ToDictionary(static value => value);",
        ["ToHashSet"] = "_ = Retained.ToHashSet();",
        ["ToList"] = "_ = Retained.ToList();",
        ["ToLookup"] = "_ = Retained.ToLookup(static value => value);",
        ["TryGetNonEnumeratedCount"] = "_ = Retained.TryGetNonEnumeratedCount(out _);",
        ["Union"] = "_ = Retained.Union(Retained);",
        ["UnionBy"] = "_ = Retained.UnionBy(Retained, static value => value);",
        ["Where"] = "_ = Retained.Where(static value => value > 0);",
        ["Zip"] = "_ = Retained.Zip(Retained);",
    };

    private static async Task<string[]> ForbiddenApiDiagnosticsAsync(string result, string statements = "", string member = "")
    {
        var diagnostics = await PluginAnalyzerCapacityTestHarness.AnalyzeAsync($$"""
            using System;
            using System.Collections.Generic;
            using System.Linq;
            using DotBoxD.Abstractions;

            [Plugin("enumerable-operator-coverage")]
            public sealed class Kernel : IEventKernel<string>
            {
                private readonly List<int> Retained = new();
                private readonly IOrderedEnumerable<int> Sorted = null!;
                {{member}}

                public bool ShouldHandle(string e, HookContext context)
                {
                    Retained.Add(e.Length);
                    {{statements}}
                    return {{result}};
                }

                public void Handle(string e, HookContext context) { }
            }
            """, "EnumerableOperatorCoverage");
        return diagnostics.Where(static diagnostic => diagnostic.Id == "DBXK001")
            .Select(static diagnostic => diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture))
            .ToArray();
    }
}
