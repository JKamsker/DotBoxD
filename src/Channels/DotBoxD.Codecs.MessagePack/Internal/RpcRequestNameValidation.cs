using System.Buffers;
using System.Text;
using MessagePack;

namespace DotBoxD.Codecs.MessagePack;

internal static class RpcRequestNameValidation
{
    /// <summary>
    /// Longest service name, method name or instance id accepted in a request, in UTF-8 bytes. These are routing
    /// keys, decoded before any dispatch limit applies and kept for as long as the request is queued, so without a
    /// bound a peer could spend a whole frame on one of them (and three times that once decoded to UTF-16).
    /// </summary>
    internal const int MaxNameUtf8Bytes = 1024;

    /// <summary>Reads a string's bytes without decoding them, so an over-long name is refused before it is allocated.</summary>
    public static ReadOnlySequence<byte>? ReadBounded(ref MessagePackReader reader, string fieldName)
    {
        var utf8 = reader.ReadStringSequence();
        return utf8 is { Length: > MaxNameUtf8Bytes }
            ? throw new RpcEnvelopeValidationException(
                $"RPC request {fieldName} is longer than {MaxNameUtf8Bytes} UTF-8 bytes.")
            : utf8;
    }

    public static string Decode(in ReadOnlySequence<byte> utf8)
    {
        if (utf8.IsSingleSegment)
        {
            return Encoding.UTF8.GetString(utf8.FirstSpan);
        }

        Span<byte> buffer = stackalloc byte[MaxNameUtf8Bytes];
        utf8.CopyTo(buffer);
        return Encoding.UTF8.GetString(buffer[..(int)utf8.Length]);
    }

    public static byte[]? ValidateRequestName(
        RpcRequestNameCache? requestNames,
        string? value,
        RpcRequestNameKind kind,
        string fieldName)
    {
        if (value is not null &&
            requestNames is not null &&
            requestNames.TryGetRegistered(value, kind, out var registeredUtf8))
        {
            return registeredUtf8;
        }

        value = RequireValue(value, fieldName);
        RpcEnvelopeStringValidation.ThrowIfMalformedUtf16(value, "request", fieldName);
        return null;
    }

    public static void ThrowIfMissingRequiredName(string? value, string fieldName)
    {
        value = RequireValue(value, fieldName);
        RpcEnvelopeStringValidation.ThrowIfMalformedUtf16(value, "request", fieldName);
    }

    private static string RequireValue(string? value, string fieldName)
    {
        if (value is null)
        {
            throw new RpcEnvelopeValidationException(
                $"RPC request is missing required {fieldName}.");
        }

        if (string.IsNullOrWhiteSpace(value))
        {
            throw new RpcEnvelopeValidationException(
                $"RPC request contains empty or whitespace required {fieldName}.");
        }

        return value;
    }
}
