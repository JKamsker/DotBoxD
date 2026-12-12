using DotBoxD.Queryable.Text;
using DotBoxD.Queryable.Translation;
using Xunit.Abstractions;

namespace DotBoxD.Kernels.Tests.Queryable;

[Collection(AllocationMeasurementCollection.Name)]
public sealed class QueryTextParsingTests(ITestOutputHelper output)
{
    [Fact]
    [Trait("Category", "AllocationMeasurement")]
    public void Parentheses_do_not_allocate_tokens_or_single_term_lists()
    {
        const string leaf = "Id == 42";
        var grouped = new string('(', 48) + leaf + new string(')', 48);

        Assert.Equal(QueryText.Parse(leaf), QueryText.Parse(grouped));
        AssertSimilarAllocations(leaf, grouped);
    }

    [Fact]
    [Trait("Category", "AllocationMeasurement")]
    public void Increasing_the_width_of_numeric_literals_does_not_allocate_substrings()
    {
        static string ListOf(string number) => "Id in [" + string.Join(", ", Enumerable.Repeat(number, 256)) + "]";
        var narrow = ListOf("1");
        var wide = ListOf("9223372036854775807");

        var values = QueryText.Parse(wide).Values;
        Assert.Equal(256, values.Count);
        Assert.Equal(long.MaxValue, values[^1].Integer);
        AssertSimilarAllocations(narrow, wide);
    }

    [Fact]
    [Trait("Category", "AllocationMeasurement")]
    public void Escaped_strings_are_decoded_directly_into_the_result()
    {
        var prefix = new string('a', 4096);
        var expected = prefix + "\"" + prefix;
        var query = $"Name == \"{prefix}\\\"{prefix}\"";
        Assert.Equal(expected, QueryText.Parse(query).Value!.String);

        var bytes = Measure(query);

        // Allow the decoded string, the AST, and a fixed amount of bookkeeping.
        Assert.True(bytes <= expected.Length * sizeof(char) + 1024, $"Allocated {bytes} bytes per parse.");
    }

    [Theory]
    [InlineData("Id == @ and X = 0", "Unexpected character '@' at position 6 in query text.")]
    [InlineData("Id bad 1 and Name = 2", "Unexpected '=' at position 18; use '==' for equality.")]
    [InlineData("Id == 1e500 and X @", "Unexpected character '@' at position 18 in query text.")]
    [InlineData("Id == 1 ] and X == \"bad\\", "Unterminated string escape in query text.")]
    [InlineData("Id == 1 ] and X == \"bad", "Unterminated string literal in query text.")]
    [InlineData("Id == 1 ] and X == \"bad\\q\" =", "Unsupported string escape '\\q' at position 23; only '\\\"' and '\\\\' are supported.")]
    [InlineData("Id == 1 ] and X == 0", "Unexpected trailing input ']' in query text.")]
    public void First_lexical_error_takes_precedence_over_syntax_errors(string text, string expected)
    {
        var error = Assert.Throws<QueryTranslationException>(() => QueryText.Parse(text));
        Assert.Equal(expected, error.Message);
    }

    [Fact]
    public void Adjacent_escapes_inside_strings_do_not_terminate_a_token()
    {
        var filter = QueryText.Parse("""Name in ["", "a\\\"b", "\\\\", "\"\""]""");

        Assert.Equal(new[] { "", "a\\\"b", "\\\\", "\"\"" }, filter.Values.Select(value => value.String));
    }

    private void AssertSimilarAllocations(string baseline, string expanded)
    {
        var standard = Measure(baseline);
        var actual = Measure(expanded);
        output.WriteLine($"Allocated bytes per parse for baseline {standard}, expanded {actual}.");
        Assert.True(actual <= standard + 64, $"Expanded input allocated {actual} bytes vs. {standard}.");
    }

    private static long Measure(string text)
    {
        const int iterations = 100;
        for (var i = 0; i < iterations; i++)
        {
            _ = QueryText.Parse(text);
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < iterations; i++)
        {
            _ = QueryText.Parse(text);
        }

        return (GC.GetAllocatedBytesForCurrentThread() - before) / iterations;
    }
}
