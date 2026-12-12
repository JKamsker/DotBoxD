using System.Text;
using System.Text.Json;
using DotBoxD.Queryable.Ast;
using DotBoxD.Queryable.Serialization;

namespace DotBoxD.Kernels.Tests.Queryable.Serialization.Values;

public sealed class QueryScalarJsonTests
{
    [Fact]
    public void Null_literal_round_trips_as_a_standalone_query_value()
    {
        var json = JsonSerializer.Serialize(QueryValue.Null, EventQueryJson.Options);
        Assert.Equal("null", json);
        Assert.Same(QueryValue.Null, Read(json));
        Assert.Equal("null", JsonSerializer.Serialize<QueryValue?>(null, EventQueryJson.Options));
    }

    [Fact]
    public void Values_deserialized_as_an_array_can_be_used_directly_for_membership()
    {
        var values = JsonSerializer.Deserialize<QueryValue[]>("[1,null,2]", EventQueryJson.Options);
        var filter = QueryFilter.In("Id", values!);
        Assert.Same(QueryValue.Null, filter.Values[1]);
    }

    [Theory]
    [InlineData("""{"kind":"ulong","metadata":{"value":"0"},"value":"123"}""")]
    [InlineData("""{"metadata":[{"kind":"decimal","value":"1"}],"value":"123","kind":"ulong"}""")]
    [InlineData("""{"value":"123","kind":"ulong","metadata":{"nested":{"kind":"guid"}}}""")]
    public void Nested_extension_fields_are_skipped_as_a_unit(string json)
        => Assert.Equal(QueryValue.FromUnsignedInteger(123), Read(json));

    [Theory]
    [InlineData("""{"kind":"ulong","value":"123","metadata":0}""")]
    [InlineData("""{"kind":"ulong","metadata":[{"value":"0"}],"value":"123"}""")]
    public async Task Streamed_extensions_are_skipped_before_the_final_buffer(string json)
    {
        var options = new JsonSerializerOptions(EventQueryJson.Options) { DefaultBufferSize = 128 };
        // The entire object fits in the first buffer, but the stream has not reached EOF.
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json + new string(' ', 512)));

        var value = await JsonSerializer.DeserializeAsync<QueryValue>(stream, options);

        Assert.Equal(QueryValue.FromUnsignedInteger(123), value);
    }

    [Theory]
    [InlineData("""{"kind":"ulong","value":"123","metadata":""")]
    [InlineData("""{"kind":"ulong","value":"123","metadata":[0,""")]
    [InlineData("""{"kind":"ulong","value":"123","metadata":true """)]
    public void Partial_input_cannot_complete_a_tagged_value_before_its_closing_brace(string json)
    {
        Assert.Throws<JsonException>(() =>
        {
            var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(json), isFinalBlock: false, state: default);
            Assert.True(reader.Read());
            new QueryValueJsonConverter().Read(ref reader, typeof(QueryValue), EventQueryJson.Options);
        });
    }

    [Theory]
    [InlineData("""{"kind":"ulong","kind":"decimal","value":"1"}""")]
    [InlineData("""{"kind":"ulong","value":"123","value":"321"}""")]
    [InlineData("""{"kind":"ulong","value":"123","\u0076alue":"321"}""")]
    [InlineData("""{"kind":7,"value":"123"}""")]
    [InlineData("""{"kind":"ulong","value":123}""")]
    public void Malformed_or_ambiguous_tagged_values_raise_json_errors(string json)
        => Assert.Throws<JsonException>(() => Read(json));

    private static QueryValue? Read(string json) =>
        JsonSerializer.Deserialize<QueryValue>(json, EventQueryJson.Options);
}
