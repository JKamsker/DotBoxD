using System.Security.Cryptography;
using System.Text;
using DotBoxD.Queryable.Ast;
using DotBoxD.Queryable.Serialization;
using Xunit.Abstractions;

namespace DotBoxD.Kernels.Tests.Queryable;

[Collection(AllocationMeasurementCollection.Name)]
public sealed class QueryFingerprintAllocationTests(ITestOutputHelper output)
{
    [Fact]
    public void Full_and_short_fingerprints_match_the_canonical_json_digest()
    {
        var document = EventQueryDocument.Create("事件", QueryFilter.And([
            QueryFilter.In("Name", [QueryValue.FromString("β"), QueryValue.Null, QueryValue.FromString("a")]),
            QueryFilter.Compare("Price", QueryComparisonOperator.LessThan, QueryValue.FromDecimal(1.50m)),
        ]), QueryProjection.Member("Name"));

        var expected = HashThroughText(document);
        Assert.Equal(expected, QueryFingerprint.Compute(document));
        Assert.Equal(expected[..12], QueryFingerprint.ComputeShort(document));
    }

    [Fact]
    [Trait("Category", "AllocationMeasurement")]
    public void Hashing_large_literals_avoids_allocating_an_intermediate_json_string()
    {
        var document = EventQueryDocument.Create("Event",
            QueryFilter.Compare("Name", QueryComparisonOperator.Equal, QueryValue.FromString(new string('a', 8192))),
            QueryProjection.Identity);

        var throughText = Measure(() => HashThroughText(document));
        var direct = Measure(() => QueryFingerprint.Compute(document));
        output.WriteLine($"Bytes per fingerprint via text {throughText}, direct {direct}.");
        Assert.True(direct + 8192 < throughText, $"Allocated {direct} bytes compared to {throughText} via text.");
    }

    private static string HashThroughText(EventQueryDocument document)
    {
        var text = EventQueryJson.Serialize(EventQueryCanonicalizer.Canonicalize(document));
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }

    private static long Measure(Func<string> compute)
    {
        const int iterations = 100;
        for (var i = 0; i < iterations; i++)
        {
            _ = compute();
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < iterations; i++)
        {
            _ = compute();
        }

        return (GC.GetAllocatedBytesForCurrentThread() - before) / iterations;
    }
}
