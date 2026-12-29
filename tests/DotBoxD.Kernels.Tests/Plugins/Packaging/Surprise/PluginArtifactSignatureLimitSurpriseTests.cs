using System.Security.Cryptography;
using DotBoxD.Plugins.Packaging;

namespace DotBoxD.Kernels.Tests.Plugins.Packaging;

public sealed class PluginArtifactSignatureLimitSurpriseTests
{
    [Fact]
    public void Verify_rejects_an_envelope_sized_signature_before_base64_decoding()
    {
        using var key = RSA.Create(2048);
        var policy = new PluginTrustPolicy(
            [new PluginPublisherKey("example.dev", Convert.ToBase64String(key.ExportSubjectPublicKeyInfo()))]);
        var artifact = PluginArtifactSigning.Sign(FireDamagePluginPackage.Create(), "example.dev", key);

        Assert.Throws<InvalidDataException>(() => policy.Verify(artifact with { Signature = "AAAA" }));

        var oversized = artifact with { Signature = new string('A', PluginArtifact.MaximumJsonLength) };
        var allocatedBeforeVerification = GC.GetAllocatedBytesForCurrentThread();

        var exception = Assert.Throws<InvalidDataException>(() => policy.Verify(oversized));
        var allocatedDuringVerification = GC.GetAllocatedBytesForCurrentThread() - allocatedBeforeVerification;

        Assert.InRange(allocatedDuringVerification, 0, 1024 * 1024);
        Assert.Contains("size limit", exception.Message, StringComparison.OrdinalIgnoreCase);
    }
}
