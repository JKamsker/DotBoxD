using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace DotBoxD.Kernels.Bindings;

/// <summary>
/// The standard binding audit fields as one immutable object. Host bindings write one audit event per call, so
/// this replaces the per-call dictionary (and the copy <see cref="SandboxAuditEvent"/> makes of any other
/// dictionary) with a few fields. The duration is kept as a number and formatted only if someone reads it.
/// Enumeration order matches the dictionary this type replaces: resourceKind, durationMs, bytesRead, bytesWritten,
/// moduleHash, policyHash, messageLength, with absent optional fields skipped.
/// </summary>
internal sealed class BindingAuditFieldMap : IReadOnlyDictionary<string, string>
{
    private const string DeterministicDuration = "0.000";
    private const int NoMessageLength = -1;

    private readonly string _resourceKind;
    private readonly double _durationMs;
    private readonly string? _bytesRead;
    private readonly string? _bytesWritten;
    private readonly string? _moduleHash;
    private readonly string? _policyHash;
    private readonly int _messageLength;
    private string? _durationText;

    internal BindingAuditFieldMap(
        string resourceKind,
        double durationMs,
        bool deterministic,
        long? bytesRead,
        long? bytesWritten,
        string? moduleHash,
        string? policyHash,
        int? messageLength = null)
    {
        _resourceKind = resourceKind;
        _durationMs = durationMs;
        _durationText = deterministic ? DeterministicDuration : null;
        _bytesRead = FormatBytes(bytesRead);
        _bytesWritten = FormatBytes(bytesWritten);
        _moduleHash = moduleHash;
        _policyHash = policyHash;
        _messageLength = messageLength ?? NoMessageLength;
        Count = 2 + (_bytesRead is null ? 0 : 1) + (_bytesWritten is null ? 0 : 1) +
                (_moduleHash is null ? 0 : 1) + (_policyHash is null ? 0 : 1) +
                (messageLength is null ? 0 : 1);
    }

    public int Count { get; }

    /// <summary>
    /// Whether <paramref name="fields"/> carry what <see cref="InMemoryAuditSink"/> requires of binding audit
    /// evidence: a resource kind, a non-negative duration, and the run's module and policy hashes.
    /// </summary>
    internal static bool HasRequiredFields(IReadOnlyDictionary<string, string>? fields, string moduleHash, string policyHash)
    {
        // This map's duration is a non-negative number by construction: no need to format and parse it.
        if (fields is BindingAuditFieldMap map)
        {
            return !string.IsNullOrWhiteSpace(map._resourceKind) &&
                   StringComparer.Ordinal.Equals(map._moduleHash, moduleHash) &&
                   StringComparer.Ordinal.Equals(map._policyHash, policyHash);
        }

        return fields is not null && DictionaryHasRequiredFields(fields, moduleHash, policyHash);
    }

    private static bool DictionaryHasRequiredFields(
        IReadOnlyDictionary<string, string> fields,
        string moduleHash,
        string policyHash)
    {
        if (!fields.TryGetValue("resourceKind", out var resourceKind) ||
            string.IsNullOrWhiteSpace(resourceKind) ||
            !fields.TryGetValue("moduleHash", out var auditModuleHash) ||
            !StringComparer.Ordinal.Equals(auditModuleHash, moduleHash) ||
            !fields.TryGetValue("policyHash", out var auditPolicyHash) ||
            !StringComparer.Ordinal.Equals(auditPolicyHash, policyHash))
        {
            return false;
        }

        return fields.TryGetValue("durationMs", out var durationMs) &&
               double.TryParse(durationMs, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) &&
               parsed >= 0;
    }

    public IEnumerable<string> Keys
    {
        get
        {
            foreach (var pair in this)
            {
                yield return pair.Key;
            }
        }
    }

    public IEnumerable<string> Values
    {
        get
        {
            foreach (var pair in this)
            {
                yield return pair.Value;
            }
        }
    }

    public string this[string key]
        => TryGetValue(key, out var value) ? value : throw new KeyNotFoundException($"audit field '{key}' is not present.");

    public bool ContainsKey(string key) => TryGetValue(key, out _);

    public bool TryGetValue(string key, [MaybeNullWhen(false)] out string value)
    {
        ArgumentNullException.ThrowIfNull(key);
        value = key switch
        {
            "resourceKind" => _resourceKind,
            "durationMs" => DurationText,
            "bytesRead" => _bytesRead,
            "bytesWritten" => _bytesWritten,
            "moduleHash" => _moduleHash,
            "policyHash" => _policyHash,
            "messageLength" => MessageLengthText,
            _ => null
        };
        return value is not null;
    }

    public IEnumerator<KeyValuePair<string, string>> GetEnumerator()
    {
        yield return new("resourceKind", _resourceKind);
        yield return new("durationMs", DurationText);
        if (_bytesRead is not null)
        {
            yield return new("bytesRead", _bytesRead);
        }

        if (_bytesWritten is not null)
        {
            yield return new("bytesWritten", _bytesWritten);
        }

        if (_moduleHash is not null)
        {
            yield return new("moduleHash", _moduleHash);
        }

        if (_policyHash is not null)
        {
            yield return new("policyHash", _policyHash);
        }

        if (MessageLengthText is { } messageLength)
        {
            yield return new("messageLength", messageLength);
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    // Formatting is deterministic, so a race between two readers stores equal strings.
    private string DurationText
        => _durationText ??= _durationMs.ToString("F3", CultureInfo.InvariantCulture);

    private string? MessageLengthText
        => _messageLength == NoMessageLength ? null : _messageLength.ToString(CultureInfo.InvariantCulture);

    private static string? FormatBytes(long? bytes)
        => bytes?.ToString(CultureInfo.InvariantCulture);
}
