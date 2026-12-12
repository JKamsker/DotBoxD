using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DotBoxD.Kernels.Model;
using DotBoxD.Queryable.Ast;
using DotBoxD.Queryable.Serialization;
using Xunit.Abstractions;

namespace DotBoxD.Kernels.Tests.Queryable;

[Collection(AllocationMeasurementCollection.Name)]
public sealed class QueryBinaryCanonicalizationAllocationTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData(QueryFilterKind.And)]
    [InlineData(QueryFilterKind.Or)]
    public void Binary_fingerprints_follow_serialized_order_for_every_pair_of_kinds(QueryFilterKind kind)
    {
        QueryFilter[] nodes =
        [
            QueryFilter.MatchAll,
            QueryFilter.And([QueryFilter.MatchAll, QueryFilter.MatchAll]),
            QueryFilter.Or([QueryFilter.MatchAll, QueryFilter.MatchAll, QueryFilter.MatchAll]),
            QueryFilter.Not(QueryFilter.MatchAll),
            QueryFilter.Compare("a", QueryComparisonOperator.Equal, QueryValue.FromString("雪\n")),
            QueryFilter.Compare("Ω", QueryComparisonOperator.Equal, QueryValue.FromString("\\\"")),
            QueryFilter.In("Item", [QueryValue.Null, QueryValue.FromDecimal(1.50m)]),
        ];

        foreach (var left in nodes)
        {
            foreach (var right in nodes)
            {
                // Use the initializer to keep even same-kind connectives nested.
                var filter = new QueryFilter { Kind = kind, Children = [left, right] };
                var document = EventQueryDocument.Create("Event", filter, QueryProjection.Identity);
                var children = filter.Children.OrderBy(
                    child => JsonSerializer.Serialize(child, EventQueryJson.Options), StringComparer.Ordinal).ToArray();
                var expected = EventQueryJson.Serialize(document with { Filter = filter with { Children = children } });
                var digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(expected)));

                Assert.Equal(expected, EventQueryJson.Serialize(EventQueryCanonicalizer.Canonicalize(document)));
                Assert.Equal(digest, QueryFingerprint.Compute(document));
                Assert.Equal(digest[..12], QueryFingerprint.ComputeShort(document));
            }
        }
    }

    [Fact]
    public void Equal_wire_keys_keep_the_original_capture_order()
    {
        var first = QueryValue.FromDecimal(1.500m) with { ParameterKey = "p9" };
        var second = QueryValue.FromDecimal(1.5m) with { ParameterKey = "p1" };
        var filter = QueryFilter.Or([
            QueryFilter.Compare("Price", QueryComparisonOperator.Equal, first),
            QueryFilter.Compare("Price", QueryComparisonOperator.Equal, second),
        ]);

        var canonical = EventQueryCanonicalizer.Canonicalize(filter);

        Assert.Same(first, canonical.Children[0].Value);
        Assert.Same(second, canonical.Children[1].Value);
    }

    [Fact]
    public void Different_kinds_still_reject_malformed_strings()
    {
        var filter = QueryFilter.And([QueryFilter.MatchAll, QueryFilter.In("Id", [QueryValue.FromString("\uD800")])]);
        var document = EventQueryDocument.Create("Event", filter, QueryProjection.Identity);

        Assert.Throws<SandboxValidationException>(() => EventQueryCanonicalizer.Canonicalize(document));
        Assert.Throws<SandboxValidationException>(() => QueryFingerprint.Compute(document));
    }

    [Fact]
    [Trait(AllocationMeasurementCollection.TraitName, AllocationMeasurementCollection.TraitValue)]
    public void Fingerprinting_nested_operands_avoids_repeated_json_keys()
    {
        var literal = new string('x', 8192);
        var filter = QueryFilter.In("Name", [QueryValue.FromString(literal), QueryValue.Null]);
        var flat = Measure(EventQueryDocument.Create("Event", filter, QueryProjection.Identity));
        for (var i = 0; i < 8; i++)
        {
            filter = i % 2 == 0
                ? QueryFilter.And([filter, QueryFilter.MatchAll])
                : QueryFilter.Or([filter, QueryFilter.MatchAll]);
        }

        var nested = Measure(EventQueryDocument.Create("Event", filter, QueryProjection.Identity));
        output.WriteLine($"Bytes per fingerprint, flat {flat}, nested {nested}.");
        Assert.True(nested < flat + literal.Length, $"Allocated {nested} bytes compared with {flat} for the flat query.");
    }

    private static long Measure(EventQueryDocument document)
    {
        const int iterations = 32;
        for (var i = 0; i < iterations; i++)
        {
            _ = QueryFingerprint.Compute(document);
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < iterations; i++)
        {
            _ = QueryFingerprint.Compute(document);
        }

        return (GC.GetAllocatedBytesForCurrentThread() - before) / iterations;
    }
}
