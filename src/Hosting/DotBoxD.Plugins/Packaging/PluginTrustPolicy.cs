using System.Security.Cryptography;
using DotBoxD.Plugins.Json;

namespace DotBoxD.Plugins.Packaging;

/// <summary>A publisher the host approves, with one of its RSA public keys.</summary>
/// <param name="Publisher">The publisher name, compared exactly.</param>
/// <param name="SubjectPublicKeyInfo">The base64 SubjectPublicKeyInfo of the RSA public key.</param>
public sealed record PluginPublisherKey(string Publisher, string SubjectPublicKeyInfo);

/// <summary>
/// Immutable, thread-safe list of publishers and keys the host trusts. Unsigned artifacts are rejected unless
/// the host opts in.
/// </summary>
public sealed class PluginTrustPolicy
{
    private readonly Dictionary<(string Publisher, string KeyId), byte[]> _keys = [];

    /// <summary>Creates a policy from the keys the host approves.</summary>
    /// <param name="approvedKeys">The approved keys. A publisher may have several, for example during rotation.</param>
    /// <param name="allowUnsigned">Accept artifacts that carry neither a key ID nor a signature.</param>
    /// <exception cref="ArgumentException">A publisher name or key is not usable.</exception>
    public PluginTrustPolicy(IEnumerable<PluginPublisherKey> approvedKeys, bool allowUnsigned = false)
    {
        ArgumentNullException.ThrowIfNull(approvedKeys);
        foreach (var approved in approvedKeys)
        {
            if (approved is null || !PluginArtifactSigning.IsValidIdentityField(approved.Publisher))
            {
                throw new ArgumentException("Approved keys need a valid publisher name.", nameof(approvedKeys));
            }

            var (keyId, publicKey) = ReadPublicKey(approved.SubjectPublicKeyInfo, nameof(approvedKeys));
            _keys[(approved.Publisher, keyId)] = publicKey;
        }

        AllowUnsigned = allowUnsigned;
    }

    /// <summary>Whether <see cref="Verify"/> accepts artifacts without a signature.</summary>
    public bool AllowUnsigned { get; }

    /// <summary>
    /// Checks the envelope and its signature, and only then parses the package. An artifact with an invalid or
    /// unapproved signature is rejected even when <see cref="AllowUnsigned"/> is true. An approved publisher may
    /// sign any plugin ID, so on an upgrade also check that the publisher stayed the same.
    /// </summary>
    /// <exception cref="InvalidDataException">The artifact is malformed, altered or not trusted.</exception>
    /// <exception cref="DotBoxD.Kernels.Model.SandboxValidationException">The package itself is not valid.</exception>
    public VerifiedPluginArtifact Verify(PluginArtifact artifact)
    {
        PluginArtifactSigning.Validate(artifact);
        var isSigned = artifact.Signature is not null || artifact.KeyId is not null;
        if (isSigned)
        {
            VerifySignature(artifact);
        }
        else if (!AllowUnsigned)
        {
            throw new InvalidDataException("The host policy rejects unsigned plugin artifacts.");
        }

        var package = PluginPackageJsonSerializer.Import(artifact.PackageJson);
        if (!string.Equals(package.Manifest.PluginId, artifact.PluginId, StringComparison.Ordinal) ||
            !string.Equals(package.Module.Version.ToString(), artifact.Version, StringComparison.Ordinal))
        {
            throw new InvalidDataException("The plugin artifact ID and version do not match its package.");
        }

        return new VerifiedPluginArtifact(artifact, package, isSigned);
    }

    private void VerifySignature(PluginArtifact artifact)
    {
        if (artifact.Signature is null ||
            artifact.KeyId is null ||
            !_keys.TryGetValue((artifact.Publisher, artifact.KeyId), out var publicKey))
        {
            throw new InvalidDataException("The plugin publisher and key are not approved by the host.");
        }

        using var key = RSA.Create();
        key.ImportSubjectPublicKeyInfo(publicKey, out _);
        if (artifact.Signature.Length > GetMaximumBase64SignatureLength(key.KeySize))
        {
            throw new InvalidDataException("The plugin signature exceeds the size limit for its approved key.");
        }

        byte[] signature;
        try
        {
            signature = Convert.FromBase64String(artifact.Signature);
        }
        catch (FormatException exception)
        {
            throw new InvalidDataException("The plugin signature is malformed.", exception);
        }

        if (!key.VerifyData(
                PluginArtifactSigning.GetSigningBytes(artifact),
                signature,
                HashAlgorithmName.SHA256,
                RSASignaturePadding.Pss))
        {
            throw new InvalidDataException("The plugin signature is not valid.");
        }
    }

    private static (string KeyId, byte[] PublicKey) ReadPublicKey(string subjectPublicKeyInfo, string parameterName)
    {
        try
        {
            var bytes = Convert.FromBase64String(subjectPublicKeyInfo ?? "");
            using var key = RSA.Create();
            key.ImportSubjectPublicKeyInfo(bytes, out var consumed);
            if (consumed == bytes.Length && key.KeySize >= PluginArtifactSigning.MinimumKeySizeBits)
            {
                return (PluginArtifactSigning.GetKeyId(key), bytes);
            }
        }
        catch (Exception exception) when (exception is FormatException or CryptographicException)
        {
            throw new ArgumentException("An approved key is not an RSA public key.", parameterName, exception);
        }

        throw new ArgumentException(
            $"Approved keys must be complete RSA public keys of at least {PluginArtifactSigning.MinimumKeySizeBits} bits.",
            parameterName);
    }

    private static int GetMaximumBase64SignatureLength(int keySizeBits)
    {
        var signatureBytes = (keySizeBits + 7) / 8;
        return ((signatureBytes + 2) / 3) * 4;
    }
}
