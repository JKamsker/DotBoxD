using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DotBoxD.Plugins.Packaging;

/// <summary>
/// A portable envelope that carries an exported plugin package with its publisher and an optional signature.
/// Nothing in it is trusted until <see cref="PluginTrustPolicy.Verify"/> accepts it.
/// </summary>
/// <param name="SchemaVersion">The envelope format, <see cref="CurrentSchemaVersion"/>.</param>
/// <param name="PluginId">The plugin ID, equal to the package's manifest ID.</param>
/// <param name="Version">The plugin version, equal to the package's module version.</param>
/// <param name="Publisher">The claimed publisher. Only a verified signature authenticates it.</param>
/// <param name="PackageJson">The exact package JSON. Any change, including formatting, breaks the signature.</param>
/// <param name="ContentHash">Lowercase hexadecimal SHA-256 of the UTF-8 bytes of <paramref name="PackageJson"/>.</param>
/// <param name="KeyId">The signing key's <see cref="PluginArtifactSigning.GetKeyId"/>, or null when unsigned.</param>
/// <param name="Signature">The base64 signature, or null when unsigned.</param>
public sealed record PluginArtifact(
    int SchemaVersion,
    string PluginId,
    string Version,
    string Publisher,
    string PackageJson,
    string ContentHash,
    string? KeyId = null,
    string? Signature = null)
{
    /// <summary>The only envelope format this version reads and writes.</summary>
    public const int CurrentSchemaVersion = 1;

    /// <summary>Maximum UTF-8 size of <see cref="PackageJson"/>, the same limit the package importer applies.</summary>
    public const int MaximumPackageBytes = 1024 * 1024;

    /// <summary>Maximum length of a serialized envelope. It fits any allowed package after JSON escaping.</summary>
    public const int MaximumJsonLength = 8 * 1024 * 1024;

    private static readonly JsonSerializerOptions s_options = new()
    {
        AllowDuplicateProperties = false,
        // The envelope is a JSON document, never inlined into HTML, so quotes need no \u0022 form.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        MaxDepth = 8,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    /// <summary>Writes the envelope as JSON.</summary>
    public string Serialize() => JsonSerializer.Serialize(this, s_options);

    /// <summary>
    /// Reads an envelope. Unknown, duplicate and missing fields are rejected. This does not verify anything.
    /// </summary>
    /// <exception cref="InvalidDataException">The JSON is too long or is not a plugin artifact.</exception>
    public static PluginArtifact Deserialize(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        if (json.Length > MaximumJsonLength)
        {
            throw new InvalidDataException("The plugin artifact exceeds the size limit.");
        }

        try
        {
            return JsonSerializer.Deserialize<PluginArtifact>(json, s_options)
                ?? throw new InvalidDataException("The JSON is not a plugin artifact.");
        }
        // The serializer reports an unpaired surrogate in the input as an ArgumentException.
        catch (Exception exception) when (exception is JsonException or ArgumentException)
        {
            throw new InvalidDataException(
                $"The JSON is not a valid version {CurrentSchemaVersion} plugin artifact.", exception);
        }
    }
}
