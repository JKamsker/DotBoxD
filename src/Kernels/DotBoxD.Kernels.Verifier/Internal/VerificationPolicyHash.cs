namespace DotBoxD.Kernels.Verifier;

using System.Security.Cryptography;
using System.Text;

/// <summary>Order-independent, length-prefixed hash of a named set of policy values.</summary>
internal static class VerificationPolicyHash
{
    public static string Compute(string prefix, IEnumerable<string> values)
    {
        var builder = new StringBuilder();
        AppendPart(builder, prefix);
        foreach (var value in values.Order(StringComparer.Ordinal))
        {
            AppendPart(builder, value);
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString()))).ToLowerInvariant();
    }

    private static void AppendPart(StringBuilder builder, string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        builder.Append(value.Length.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append(':').Append(value);
    }
}
