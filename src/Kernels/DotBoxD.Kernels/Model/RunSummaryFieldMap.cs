using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace DotBoxD.Kernels.Model;

/// <summary>
/// One run's summary audit fields: a shared <see cref="RunSummaryAuditTemplate"/> plus that run's usage counters.
/// Immutable and null-free, so <see cref="Bindings.SandboxAuditEvent"/> adopts it instead of copying it. A counter
/// is formatted the first time it is read; formatting is deterministic, so racing readers store equal strings.
/// </summary>
internal sealed class RunSummaryFieldMap : IReadOnlyDictionary<string, string>
{
    private readonly RunSummaryAuditTemplate _template;
    private readonly long[] _usage;
    private readonly string?[] _usageText;

    internal RunSummaryFieldMap(RunSummaryAuditTemplate template, long[] usage)
    {
        _template = template;
        _usage = usage;
        _usageText = new string?[usage.Length];
    }

    public int Count => _template.Keys.Length;

    public IEnumerable<string> Keys => _template.Keys;

    public IEnumerable<string> Values
    {
        get
        {
            for (var i = 0; i < _template.Keys.Length; i++)
            {
                yield return ValueAt(i);
            }
        }
    }

    public string this[string key]
        => TryGetValue(key, out var value) ? value : throw new KeyNotFoundException($"audit field '{key}' is not present.");

    public bool ContainsKey(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return _template.Index.ContainsKey(key);
    }

    public bool TryGetValue(string key, [MaybeNullWhen(false)] out string value)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (_template.Index.TryGetValue(key, out var index))
        {
            value = ValueAt(index);
            return true;
        }

        value = null;
        return false;
    }

    public IEnumerator<KeyValuePair<string, string>> GetEnumerator()
    {
        for (var i = 0; i < _template.Keys.Length; i++)
        {
            yield return new(_template.Keys[i], ValueAt(i));
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    private string ValueAt(int index)
    {
        var slot = _template.UsageSlots[index];
        return slot < 0
            ? _template.StaticValues[index]!
            : _usageText[slot] ??= _usage[slot].ToString(CultureInfo.InvariantCulture);
    }
}
