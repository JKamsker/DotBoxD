using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using DotBoxD.Kernels.Model;
using DotBoxD.Plugins.Json;
using DotBoxD.Plugins.Packaging;

namespace DotBoxD.Kernels.Tests.Plugins.Packaging;

public sealed class PluginArtifactTests : IDisposable
{
    private const string Publisher = "example.dev";
    private readonly RSA _key = RSA.Create(2048);

    public void Dispose() => _key.Dispose();

    [Fact]
    public void Signed_artifact_round_trips_and_yields_the_package_identity()
    {
        var package = FireDamagePluginPackage.Create();
        var artifact = PluginArtifactSigning.Sign(package, Publisher, _key);

        var verified = Trust(_key).Verify(PluginArtifact.Deserialize(artifact.Serialize()));

        Assert.True(verified.IsSigned);
        Assert.Equal(Publisher, verified.Publisher);
        Assert.Equal(artifact, verified.Artifact);
        Assert.Equal(package.Manifest.PluginId, verified.Identity.Id);
        Assert.Equal(package.Module.Version.ToString(), verified.Identity.Version);
        Assert.Equal(artifact.PackageJson, PluginPackageJsonSerializer.Export(verified.Package));
    }

    [Theory]
    [InlineData("schema")]
    [InlineData("pluginId")]
    [InlineData("version")]
    [InlineData("publisher")]
    [InlineData("package")]
    [InlineData("packageAndHash")]
    [InlineData("hash")]
    [InlineData("keyId")]
    [InlineData("noKeyId")]
    [InlineData("noSignature")]
    [InlineData("malformedSignature")]
    [InlineData("emptySignature")]
    public void Any_change_to_a_signed_artifact_is_rejected_even_when_unsigned_is_allowed(string change)
    {
        // Another approved publisher shares the key, so only the signature protects the publisher field.
        var policy = new PluginTrustPolicy([Approve(Publisher, _key), Approve("other.dev", _key)], allowUnsigned: true);
        var artifact = PluginArtifactSigning.Sign(FireDamagePluginPackage.Create(), Publisher, _key);
        var changedJson = artifact.PackageJson + " ";
        var tampered = change switch
        {
            "schema" => artifact with { SchemaVersion = 2 },
            "pluginId" => artifact with { PluginId = "other" },
            "version" => artifact with { Version = "9.9.9" },
            "publisher" => artifact with { Publisher = "other.dev" },
            "package" => artifact with { PackageJson = changedJson },
            "packageAndHash" => artifact with
            {
                PackageJson = changedJson,
                ContentHash = PluginArtifactSigning.ComputeContentHash(changedJson)
            },
            "hash" => artifact with { ContentHash = new string('0', 64) },
            "keyId" => artifact with { KeyId = new string('0', 64) },
            "noKeyId" => artifact with { KeyId = null },
            "noSignature" => artifact with { Signature = null },
            "malformedSignature" => artifact with { Signature = "not base64!" },
            _ => artifact with { Signature = "" }
        };

        policy.Verify(artifact);
        Assert.Throws<InvalidDataException>(() => policy.Verify(tampered));
    }

    [Fact]
    public void Unsigned_artifacts_need_an_explicit_policy_and_have_no_authenticated_publisher()
    {
        var artifact = PluginArtifactSigning.CreateUnsigned(FireDamagePluginPackage.Create(), Publisher);

        Assert.Throws<InvalidDataException>(() => Trust(_key).Verify(artifact));
        var verified = new PluginTrustPolicy([], allowUnsigned: true).Verify(artifact);

        Assert.False(verified.IsSigned);
        Assert.Null(verified.Publisher);
    }

    [Fact]
    public void Unapproved_keys_and_publishers_are_rejected()
    {
        using var other = RSA.Create(2048);
        var package = FireDamagePluginPackage.Create();

        Assert.Throws<InvalidDataException>(
            () => Trust(_key).Verify(PluginArtifactSigning.Sign(package, Publisher, other)));
        Assert.Throws<InvalidDataException>(
            () => Trust(_key).Verify(PluginArtifactSigning.Sign(package, "other.dev", _key)));
    }

    [Fact]
    public void Key_rotation_accepts_every_approved_key_of_a_publisher()
    {
        using var next = RSA.Create(2048);
        var policy = new PluginTrustPolicy([Approve(Publisher, _key), Approve(Publisher, next)]);
        var package = FireDamagePluginPackage.Create();

        Assert.True(policy.Verify(PluginArtifactSigning.Sign(package, Publisher, _key)).IsSigned);
        Assert.True(policy.Verify(PluginArtifactSigning.Sign(package, Publisher, next)).IsSigned);
    }

    [Fact]
    public void Signer_can_hand_write_the_artifact_from_the_documented_layout()
    {
        var package = FireDamagePluginPackage.Create();
        var json = PluginPackageJsonSerializer.Export(package);
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(json)));
        var keyId = Convert.ToHexStringLower(SHA256.HashData(_key.ExportSubjectPublicKeyInfo()));
        var version = package.Module.Version.ToString();
        byte[] payload =
        [
            .. Field("DotBoxD.PluginArtifact.v1.RSA-PSS-SHA256"), .. Field(package.Manifest.PluginId),
            .. Field(version), .. Field(Publisher), .. Field(keyId), .. Field(hash)
        ];
        var signature = _key.SignData(payload, HashAlgorithmName.SHA256, RSASignaturePadding.Pss);
        var artifact = new PluginArtifact(
            1, package.Manifest.PluginId, version, Publisher, json, hash, keyId, Convert.ToBase64String(signature));

        Assert.Equal(payload, PluginArtifactSigning.GetSigningBytes(artifact));
        Assert.True(Trust(_key).Verify(artifact).IsSigned);
    }

    [Fact]
    public void Signed_identity_must_match_the_package_it_carries()
    {
        var artifact = PluginArtifactSigning.CreateUnsigned(FireDamagePluginPackage.Create(), Publisher);

        foreach (var mismatch in new[] { artifact with { PluginId = "other" }, artifact with { Version = "9.9.9" } })
        {
            var keyed = mismatch with { KeyId = PluginArtifactSigning.GetKeyId(_key) };
            var signature = _key.SignData(
                PluginArtifactSigning.GetSigningBytes(keyed), HashAlgorithmName.SHA256, RSASignaturePadding.Pss);

            Assert.Throws<InvalidDataException>(
                () => Trust(_key).Verify(keyed with { Signature = Convert.ToBase64String(signature) }));
        }
    }

    [Fact]
    public void Trust_is_checked_before_the_package_is_parsed()
    {
        const string Json = "not a package";
        var artifact = new PluginArtifact(
            1, "plugin", "1.0.0", Publisher, Json, PluginArtifactSigning.ComputeContentHash(Json));

        var badSignature = artifact with
        {
            KeyId = PluginArtifactSigning.GetKeyId(_key),
            Signature = Convert.ToBase64String(new byte[256])
        };

        Assert.Throws<InvalidDataException>(() => Trust(_key).Verify(artifact));
        Assert.Throws<InvalidDataException>(() => Trust(_key).Verify(badSignature));
        Assert.Throws<InvalidDataException>(() => new PluginTrustPolicy([]).Verify(badSignature));
        Assert.Throws<SandboxValidationException>(
            () => new PluginTrustPolicy([], allowUnsigned: true).Verify(artifact));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData(" example.dev")]
    [InlineData("example.dev ")]
    [InlineData("example\n.dev")]
    public void Publisher_names_must_be_clean_text(string publisher)
    {
        Assert.Throws<InvalidDataException>(
            () => PluginArtifactSigning.CreateUnsigned(FireDamagePluginPackage.Create(), publisher));
        Assert.Throws<ArgumentException>(() => new PluginTrustPolicy([Approve(publisher, _key)]));
    }

    [Fact]
    public void Every_identity_field_and_the_package_are_validated()
    {
        var artifact = PluginArtifactSigning.CreateUnsigned(FireDamagePluginPackage.Create(), Publisher)
            with
        { KeyId = PluginArtifactSigning.GetKeyId(_key) };

        PluginArtifactSigning.GetSigningBytes(artifact with { Publisher = new string('a', 256) });
        foreach (var invalid in new[]
        {
            artifact with { Publisher = new string('a', 257) },
            artifact with { PluginId = artifact.PluginId + " " },
            artifact with { Version = "" },
            artifact with { PackageJson = null! }
        })
        {
            Assert.Throws<InvalidDataException>(() => PluginArtifactSigning.GetSigningBytes(invalid));
        }
    }

    [Fact]
    public void Invalid_unicode_and_oversized_packages_are_rejected()
    {
        var artifact = PluginArtifactSigning.CreateUnsigned(FireDamagePluginPackage.Create(), Publisher);
        var policy = new PluginTrustPolicy([], allowUnsigned: true);

        Assert.Throws<InvalidDataException>(() => PluginArtifactSigning.ComputeContentHash("\ud800"));
        Assert.Throws<InvalidDataException>(() => policy.Verify(artifact with { PackageJson = "\ud800" }));
        foreach (var length in new[] { PluginArtifact.MaximumPackageBytes + 1, PluginArtifact.MaximumPackageBytes / 2 })
        {
            var json = new string('\u20ac', length);
            Assert.Throws<InvalidDataException>(() => policy.Verify(artifact with
            {
                PackageJson = json,
                ContentHash = PluginArtifactSigning.ComputeContentHash(json)
            }));
        }
    }

    [Fact]
    public void Envelope_json_is_strict()
    {
        var json = PluginArtifactSigning.CreateUnsigned(FireDamagePluginPackage.Create(), Publisher).Serialize();

        foreach (var invalid in new[]
        {
            json[..^1] + ",\"schemaVersion\":1}",
            json[..^1] + ",\"extra\":1}",
            json.Replace("\"publisher\"", "\"Publisher\"", StringComparison.Ordinal),
            json.Replace("\"example.dev\"", "null", StringComparison.Ordinal),
            json.Replace("example.dev", "\ud800", StringComparison.Ordinal),
            json + new string(' ', PluginArtifact.MaximumJsonLength),
            "null", "{}", "[]", ""
        })
        {
            Assert.Throws<InvalidDataException>(() => PluginArtifact.Deserialize(invalid));
        }
    }

    [Fact]
    public void Weak_and_malformed_keys_are_rejected()
    {
        using var weak = RSA.Create(1024);
        var valid = Approve(Publisher, _key).SubjectPublicKeyInfo;
        var trailing = Convert.ToBase64String([.. Convert.FromBase64String(valid), 0]);

        Assert.Throws<ArgumentException>(
            () => PluginArtifactSigning.Sign(FireDamagePluginPackage.Create(), Publisher, weak));
        Assert.Throws<ArgumentException>(() => new PluginTrustPolicy([Approve(Publisher, weak)]));
        Assert.Throws<ArgumentException>(() => new PluginTrustPolicy([null!]));
        foreach (var malformed in new[] { "", "not base64!", "AAAA", trailing })
        {
            Assert.Throws<ArgumentException>(
                () => new PluginTrustPolicy([new PluginPublisherKey(Publisher, malformed)]));
        }
    }

    [Fact]
    public void Signing_bytes_require_a_key_id()
        => Assert.Throws<InvalidDataException>(() => PluginArtifactSigning.GetSigningBytes(
            PluginArtifactSigning.CreateUnsigned(FireDamagePluginPackage.Create(), Publisher)));

    private static byte[] Field(string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        var length = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(length, bytes.Length);
        return [.. length, .. bytes];
    }

    private static PluginPublisherKey Approve(string publisher, RSA key)
        => new(publisher, Convert.ToBase64String(key.ExportSubjectPublicKeyInfo()));

    private static PluginTrustPolicy Trust(RSA key) => new([Approve(Publisher, key)]);
}
