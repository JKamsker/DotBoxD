namespace DotArena.Server.Plugins.State;

/// <summary>
/// Which plugin owns a plugin-chosen name (a perk id or a bot behavior). A name belongs to the plugin the configuration
/// reserves it for, or else to the first plugin that claims it, and it stays with that plugin for the host's lifetime.
/// A name freed when its plugin stops, crashes or restarts could otherwise be taken over by another plugin, together
/// with the operator's approval, the players who chose it and the bots spawned for it. Not thread-safe: callers lock.
/// </summary>
internal sealed class NameClaims
{
    private readonly Dictionary<string, string> _owners;
    private readonly Dictionary<string, int> _counts = new(StringComparer.Ordinal);
    private readonly int _maxPerOwner;

    public NameClaims(IEnumerable<KeyValuePair<string, string>>? reserved, int maxPerOwner)
    {
        _maxPerOwner = maxPerOwner;
        _owners = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, owner) in reserved ?? [])
        {
            if (_owners.TryGetValue(name, out var other) && other != owner)
            {
                throw new ArgumentException($"'{name}' is reserved for both '{other}' and '{owner}'.", nameof(reserved));
            }

            _owners[name] = owner;
        }
    }

    /// <summary>Whether any plugin owns <paramref name="name"/> (by reservation or by claim).</summary>
    public bool IsClaimed(string name) => _owners.ContainsKey(name);

    /// <summary>Whether <see cref="TryClaim"/> would succeed for <paramref name="owner"/>, without claiming.</summary>
    public bool CanClaim(string name, string owner)
        => _owners.TryGetValue(name, out var current) ? current == owner : _counts.GetValueOrDefault(owner) < _maxPerOwner;

    /// <summary>Whether <paramref name="owner"/> owns <paramref name="name"/>, claiming it if nobody does and the owner has room.</summary>
    public bool TryClaim(string name, string owner)
    {
        if (_owners.TryGetValue(name, out var current))
        {
            return current == owner;
        }

        // Claims are never released, so this caps how many names one plugin can hold over the host's lifetime.
        var count = _counts.GetValueOrDefault(owner);
        if (count >= _maxPerOwner)
        {
            return false;
        }

        _owners[name] = owner;
        _counts[owner] = count + 1;
        return true;
    }
}
