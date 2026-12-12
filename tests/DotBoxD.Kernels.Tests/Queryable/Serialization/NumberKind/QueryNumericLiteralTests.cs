using System.Text.Json;
using DotBoxD.Queryable.Ast;
using DotBoxD.Queryable.Execution;
using DotBoxD.Queryable.Serialization;
using DotBoxD.Queryable.Text;
using DotBoxD.Queryable.Translation;

namespace DotBoxD.Kernels.Tests.Queryable.Serialization.NumberKind;

public sealed class QueryNumericLiteralTests
{
    [Theory]
    [InlineData("9223372036854775808", 9223372036854775808UL)]
    [InlineData("18446744073709551615", ulong.MaxValue)]
    public void Large_integer_literals_do_not_match_adjacent_ids(string literal, ulong id)
    {
        var filter = QueryText.Parse($"Id == {literal}");
        var text = filter.Value!;
        var json = JsonSerializer.Deserialize<QueryValue>(literal, EventQueryJson.Options)!;

        Assert.False(QueryValueComparer.AreEqual(id - 1, text, ignoreCase: false));
        Assert.False(QueryValueComparer.AreEqual(id - 1, json, ignoreCase: false));
        Assert.Equal(QueryValue.FromUnsignedInteger(id), text);
        Assert.Equal(text, json);
        Assert.Equal(text, QueryText.Parse(QueryText.Format(filter)).Value);
    }

    [Theory]
    [InlineData("18446744073709551616")]
    [InlineData("-9223372036854775809")]
    [InlineData("1e400")]
    public void Out_of_range_numbers_raise_format_specific_errors(string literal)
    {
        Assert.Throws<QueryTranslationException>(() => QueryText.Parse($"Id in [1, {literal}]"));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<QueryValue>(literal, EventQueryJson.Options));
    }

    [Theory]
    [InlineData("0.00000000000000000000000000001")]
    [InlineData("12345678901234567890123456789.1")]
    public void Decimal_literals_cannot_silently_round(string literal)
    {
        Assert.Throws<QueryTranslationException>(() => QueryText.Parse($"Price == {literal}m"));
        Assert.Throws<JsonException>(() => ParseTaggedDecimal(literal));
    }

    [Fact]
    public void Decimal_trailing_zeros_beyond_the_scale_limit_are_exact()
    {
        const string literal = "0.000000000000000000000000000100";
        var expected = QueryValue.FromDecimal(0.0000000000000000000000000001m);
        Assert.Equal(expected, QueryText.Parse($"Price == {literal}m").Value);
        Assert.Equal(expected, ParseTaggedDecimal(literal));
    }

    [Fact]
    public void Exponent_notation_remains_floating_point()
    {
        const string literal = "18446744073709551616e0";
        var expected = QueryValue.FromNumber(18446744073709551616d);
        Assert.Equal(expected, QueryText.Parse($"Value == {literal}").Value);
        Assert.Equal(expected, JsonSerializer.Deserialize<QueryValue>(literal, EventQueryJson.Options));
    }

    private static QueryValue? ParseTaggedDecimal(string literal) =>
        JsonSerializer.Deserialize<QueryValue>($$"""{"kind":"decimal","value":"{{literal}}"}""", EventQueryJson.Options);
}
