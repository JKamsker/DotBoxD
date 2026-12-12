using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Xunit;
using Xunit.Abstractions;

namespace DotBoxD.Services.Tests.Generated;

public sealed class RpcManifestFingerprintTests(ITestOutputHelper output)
{
    [Fact]
    public void Fingerprint_is_lowercase_sha256_of_the_serialized_utf8_bytes()
    {
        var original = Manifest();
        var updated = original with { FormatVersion = -123 };
        foreach (var manifest in new[] { new RpcContractManifest([]), original, updated })
        {
            var bytes = Encoding.UTF8.GetBytes(manifest.Serialize());

            Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(bytes)), manifest.Fingerprint);
        }
    }

    [Fact]
    [Trait("Category", "AllocationMeasurement")]
    public void Fingerprinting_avoids_per_byte_hex_strings()
    {
        var manifest = Manifest();
        var perByte = Measure(() => FormatPerByte(manifest));
        var direct = Measure(() => manifest.Fingerprint);

        output.WriteLine($"Allocated bytes per fingerprint via individual byte strings {perByte}, direct {direct}.");
        Assert.True(direct + 512 < perByte, $"Allocated {direct} bytes compared to {perByte} via individual byte strings.");
    }

    private static RpcContractManifest Manifest() => new([
        new RpcContractService("orders/β", "ICatalog", [
            new RpcContractMethod("get|price", "System.String|📕"),
            new RpcContractMethod("put", "a\nb")]),
    ]);

    private static string FormatPerByte(RpcContractManifest manifest)
    {
        // Match the netstandard2.1 library's SHA-256 API to isolate the hex formatting cost.
        using var sha256 = SHA256.Create();
        var hash = sha256.ComputeHash(Encoding.UTF8.GetBytes(manifest.Serialize()));
        return string.Concat(hash.Select(value => value.ToString("x2", CultureInfo.InvariantCulture)));
    }

    private static long Measure(Func<string> compute)
    {
        const int iterations = 256;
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
