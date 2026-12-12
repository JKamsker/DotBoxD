using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace DotBoxD.Services.Generated;

internal static class RpcContractManifestFormat
{
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public static string Fingerprint(RpcContractManifest manifest)
    {
        using var sha256 = SHA256.Create();
        var digest = sha256.ComputeHash(Utf8.GetBytes(Serialize(manifest)));
        // netstandard2.1 lacks Convert.ToHexStringLower. Fill the result in one pass.
        return string.Create(digest.Length * 2, digest, static (text, bytes) =>
        {
            const string Hex = "0123456789abcdef";
            for (var i = 0; i < bytes.Length; i++)
            {
                text[2 * i] = Hex[bytes[i] >> 4];
                text[2 * i + 1] = Hex[bytes[i] & 0xF];
            }
        });
    }

    public static string Serialize(RpcContractManifest manifest)
    {
        var text = new StringBuilder("manifest|");
        text.Append(manifest.FormatVersion.ToString(CultureInfo.InvariantCulture)).Append('\n');
        foreach (var service in manifest.Services)
        {
            WriteRow(text, "service", service.WireName, service.ContractType);
            foreach (var method in service.Methods)
            {
                WriteRow(text, "method", method.WireName, method.Signature);
            }
        }

        return text.ToString();
    }

    private static void WriteRow(StringBuilder text, string kind, string name, string value)
        => text.Append(kind).Append('|').Append(Encode(name)).Append('|').Append(Encode(value)).Append('\n');

    public static string Encode(string value) => Convert.ToBase64String(Utf8.GetBytes(value));

    public static RpcContractManifest Deserialize(string text)
    {
        if (text is null)
        {
            throw new ArgumentNullException(nameof(text));
        }

        using var reader = new StringReader(text);
        var version = ReadVersion(reader.ReadLine());
        var services = new List<RpcContractService>();
        var line = 2;
        var row = reader.ReadLine();
        try
        {
            while (row is not null)
            {
                var (name, type) = ReadRow(row, "service");
                var methods = new List<RpcContractMethod>();
                line++;
                row = reader.ReadLine();
                while (row is not null && row.StartsWith("method|", StringComparison.Ordinal))
                {
                    var (method, signature) = ReadRow(row, "method");
                    methods.Add(new RpcContractMethod(method, signature));
                    line++;
                    row = reader.ReadLine();
                }

                services.Add(new RpcContractService(name, type, methods));
            }
        }
        catch (Exception ex) when (ex is FormatException or ArgumentException)
        {
            throw new FormatException($"Invalid RPC contract manifest on line {line}. {ex.Message}", ex);
        }

        try
        {
            return new RpcContractManifest(services) { FormatVersion = version };
        }
        catch (ArgumentException ex)
        {
            throw new FormatException("Invalid RPC contract manifest. " + ex.Message, ex);
        }
    }

    private static int ReadVersion(string? header)
    {
        const string prefix = "manifest|";
        if (header is null || !header.StartsWith(prefix, StringComparison.Ordinal) ||
            !int.TryParse(header.AsSpan(prefix.Length), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var version))
        {
            throw new FormatException("Expected an RPC manifest header with a numeric version on line 1.");
        }

        return version;
    }

    private static (string Name, string Value) ReadRow(string row, string expectedKind)
    {
        var fields = row.Split('|');
        if (fields.Length != 3 || !string.Equals(fields[0], expectedKind, StringComparison.Ordinal))
        {
            throw new FormatException($"Expected a {expectedKind} row with two fields.");
        }

        return (Decode(fields[1]), Decode(fields[2]));
    }

    private static string Decode(string field)
    {
        var value = Utf8.GetString(Convert.FromBase64String(field));
        // Check the field while the reader still points to its row. Service objects
        // are constructed only after reading all of their methods.
        return string.IsNullOrWhiteSpace(value)
            ? throw new FormatException("Manifest fields cannot be blank.")
            : value;
    }
}
