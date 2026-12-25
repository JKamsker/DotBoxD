using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using DotBoxD.Plugins.Json;

namespace DotBoxD.Plugins.Packaging;

/// <summary>Creates plugin artifacts and signs them with RSA-PSS and SHA-256.</summary>
public static class PluginArtifactSigning
{
    /// <summary>Smallest accepted RSA key, for signing and for trust.</summary>
    public const int MinimumKeySizeBits = 2048;

    private const string SigningDomain = "DotBoxD.PluginArtifact.v1.RSA-PSS-SHA256";
    private const int MaximumIdentityLength = 256;

    private static readonly UTF8Encoding s_strictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>
    /// Wraps a package without signing it. The plugin ID and version come from the package itself.
    /// </summary>
    public static PluginArtifact CreateUnsigned(PluginPackage package, string publisher)
    {
        ArgumentNullException.ThrowIfNull(package);
        var json = PluginPackageJsonSerializer.Export(package);
        var artifact = new PluginArtifact(
            PluginArtifact.CurrentSchemaVersion,
            package.Manifest.PluginId,
            package.Module.Version.ToString(),
            publisher,
            json,
            ComputeContentHash(json));
        Validate(artifact);
        return artifact;
    }

    /// <summary>Wraps and signs a package. The caller keeps ownership of <paramref name="privateKey"/>.</summary>
    public static PluginArtifact Sign(PluginPackage package, string publisher, RSA privateKey)
    {
        ArgumentNullException.ThrowIfNull(privateKey);
        if (privateKey.KeySize < MinimumKeySizeBits)
        {
            throw new ArgumentException(
                $"RSA signing keys must have at least {MinimumKeySizeBits} bits.",
                nameof(privateKey));
        }

        var artifact = CreateUnsigned(package, publisher) with { KeyId = GetKeyId(privateKey) };
        var signature = privateKey.SignData(
            GetSigningBytes(artifact),
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pss);
        return artifact with { Signature = Convert.ToBase64String(signature) };
    }

    /// <summary>Lowercase hexadecimal SHA-256 of the key's SubjectPublicKeyInfo.</summary>
    public static string GetKeyId(RSA key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return Convert.ToHexStringLower(SHA256.HashData(key.ExportSubjectPublicKeyInfo()));
    }

    /// <summary>Lowercase hexadecimal SHA-256 of the UTF-8 bytes of <paramref name="packageJson"/>.</summary>
    /// <exception cref="InvalidDataException">The text is not valid Unicode.</exception>
    public static string ComputeContentHash(string packageJson)
    {
        ArgumentNullException.ThrowIfNull(packageJson);
        return Convert.ToHexStringLower(SHA256.HashData(Encode(packageJson)));
    }

    /// <summary>
    /// The exact bytes to sign, so an HSM or another external signer can produce the same artifact. They are
    /// these strings in order, each as a four-byte big-endian UTF-8 length followed by the UTF-8 bytes:
    /// <c>DotBoxD.PluginArtifact.v1.RSA-PSS-SHA256</c>, plugin ID, version, publisher, key ID and content hash.
    /// Set <see cref="PluginArtifact.KeyId"/> first.
    /// </summary>
    /// <exception cref="InvalidDataException">The artifact is malformed or has no key ID.</exception>
    public static byte[] GetSigningBytes(PluginArtifact artifact)
    {
        Validate(artifact);
        if (string.IsNullOrEmpty(artifact.KeyId))
        {
            throw new InvalidDataException("The plugin artifact has no key ID to sign for.");
        }

        using var buffer = new MemoryStream();
        foreach (var field in new[]
        {
            SigningDomain, artifact.PluginId, artifact.Version, artifact.Publisher, artifact.KeyId, artifact.ContentHash
        })
        {
            WriteField(buffer, field);
        }

        return buffer.ToArray();
    }

    /// <summary>Checks the envelope's shape and content hash. It says nothing about who made it.</summary>
    internal static void Validate(PluginArtifact artifact)
    {
        ArgumentNullException.ThrowIfNull(artifact);
        if (artifact.SchemaVersion != PluginArtifact.CurrentSchemaVersion)
        {
            throw new InvalidDataException("The plugin artifact schema version is not supported.");
        }

        ValidateIdentityField(artifact.PluginId, "plugin ID");
        ValidateIdentityField(artifact.Version, "version");
        ValidateIdentityField(artifact.Publisher, "publisher");
        // UTF-8 never needs fewer bytes than chars, so the length check bounds the encoding work.
        if (artifact.PackageJson is null ||
            artifact.PackageJson.Length > PluginArtifact.MaximumPackageBytes ||
            Encode(artifact.PackageJson) is not { Length: <= PluginArtifact.MaximumPackageBytes } package)
        {
            throw new InvalidDataException("The plugin package is missing or exceeds the size limit.");
        }

        if (!string.Equals(
                artifact.ContentHash,
                Convert.ToHexStringLower(SHA256.HashData(package)),
                StringComparison.Ordinal))
        {
            throw new InvalidDataException("The plugin content hash does not match the package.");
        }
    }

    /// <summary>
    /// Applies the limits of <see cref="DotBoxD.Capabilities.PluginIdentity"/>, and rejects surrounding
    /// whitespace, which that type trims, so a signed value and the installed identity never differ.
    /// </summary>
    internal static bool IsValidIdentityField(string? value)
        => !string.IsNullOrWhiteSpace(value) &&
           value.Length <= MaximumIdentityLength &&
           !value.Any(char.IsControl) &&
           !char.IsWhiteSpace(value[0]) &&
           !char.IsWhiteSpace(value[^1]);

    private static void ValidateIdentityField(string? value, string name)
    {
        if (!IsValidIdentityField(value))
        {
            throw new InvalidDataException(
                $"The plugin artifact {name} must be 1 to {MaximumIdentityLength} characters " +
                "without control characters or surrounding whitespace.");
        }
    }

    private static void WriteField(MemoryStream buffer, string value)
    {
        var bytes = Encode(value);
        Span<byte> length = stackalloc byte[sizeof(int)];
        BinaryPrimitives.WriteInt32BigEndian(length, bytes.Length);
        buffer.Write(length);
        buffer.Write(bytes);
    }

    // A lossy encoder would map different invalid strings to the same signed bytes.
    private static byte[] Encode(string value)
    {
        try
        {
            return s_strictUtf8.GetBytes(value);
        }
        catch (EncoderFallbackException exception)
        {
            throw new InvalidDataException("The plugin artifact contains invalid Unicode text.", exception);
        }
    }
}
