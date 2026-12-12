using System.Text.Json;
using DotBoxD.Queryable.Ast;
using DotBoxD.Queryable.Serialization;

namespace DotBoxD.Kernels.Tests.Queryable;

public sealed class QueryEnumJsonTests
{
    [Theory]
    [InlineData("999")]
    [InlineData("-1")]
    [InlineData("\"999\"")]
    [InlineData("\"gt,neq\"")]
    [InlineData("\"eq,eq\"")]
    public void A_comparison_requires_one_known_operator(string op)
    {
        var json = $$"""{"kind":"compare","path":"Id","op":{{op}},"value":7}""";

        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<QueryFilter>(json, EventQueryJson.Options));
        Assert.Throws<JsonException>(() => EventQueryJson.Deserialize($$"""{"event":"Order","filter":{{json}} }"""));
    }

    [Theory]
    [InlineData("""{"event":"Order","filter":{"kind":"and,or","term":{"kind":"all"}}}""")]
    [InlineData("""{"event":"Order","projection":{"kind":"identity,member","path":"Id"}}""")]
    public void A_node_cannot_combine_multiple_kinds(string json)
        => Assert.Throws<JsonException>(() => EventQueryJson.Deserialize(json));

    [Theory]
    [InlineData("2")]
    [InlineData("\"gt\"")]
    public void Known_numeric_and_named_tokens_keep_their_meaning(string op)
    {
        var json = $$"""{"kind":4,"path":"Id","op":{{op}},"value":7}""";
        var filter = JsonSerializer.Deserialize<QueryFilter>(json, EventQueryJson.Options);

        Assert.Equal(QueryComparisonOperator.GreaterThan, filter!.Operator);
    }

    [Fact]
    public void The_factory_rejects_an_undefined_comparison_operator_at_construction()
    {
        var error = Assert.Throws<ArgumentOutOfRangeException>(() =>
            QueryFilter.Compare("Id", (QueryComparisonOperator)999, QueryValue.FromInteger(7)));

        Assert.Equal("op", error.ParamName);
    }
}
