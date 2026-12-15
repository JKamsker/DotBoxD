using System.Text.RegularExpressions;
using DotArena.Contracts.Ipc;

namespace DotArena.Server.Plugins.State;

/// <summary>
/// Perks offered by plugins and approved by the operator. A perk is <i>active</i> only while its owning plugin
/// is connected and the perk is approved; the engine asks <see cref="IsActive"/> before every evaluation, so a
/// revoked perk or a disconnected plugin stops affecting the game on the very next tick.
/// </summary>
public sealed partial class PerkCatalog
{
    private readonly object _gate = new();
    private readonly Dictionary<string, (string Owner, PerkDescriptor Perk)> _offered = new(StringComparer.Ordinal);
    private readonly HashSet<string> _approved;
    private readonly bool _approveAll;
    private int _version;

    public PerkCatalog(IEnumerable<string> approvedPerks)
    {
        _approved = new HashSet<string>(approvedPerks, StringComparer.Ordinal);
        _approveAll = _approved.Remove("*");
    }

    /// <summary>Changes whenever the active perk list changes (clients resend the catalog).</summary>
    public int Version => Volatile.Read(ref _version);

    public int Offer(string owner, IReadOnlyList<PerkDescriptor> perks)
    {
        var accepted = 0;
        var changed = false;
        lock (_gate)
        {
            // A plugin owns at most MaxPerksPerOwner perks in total, however many times it offers new ones.
            var owned = _offered.Count(p => p.Value.Owner == owner);
            foreach (var perk in perks.Take(MaxPerksPerOwner))
            {
                if (!IsValid(perk) ||
                    (_offered.TryGetValue(perk.Id, out var existing) && existing.Owner != owner))
                {
                    continue;
                }

                var isNew = existing.Owner is null;
                if (isNew && owned >= MaxPerksPerOwner)
                {
                    continue;
                }

                owned += isNew ? 1 : 0;
                changed |= isNew || existing.Perk != perk;
                _offered[perk.Id] = (owner, perk);
                if (_approveAll)
                {
                    changed |= _approved.Add(perk.Id);
                }

                accepted += _approved.Contains(perk.Id) ? 1 : 0;
            }

            // Only a real change bumps the version: every bump resends the catalog to every connected player.
            if (changed)
            {
                _version++;
            }
        }

        return accepted;
    }

    public void RemoveOwner(string owner)
    {
        lock (_gate)
        {
            var removed = _offered.Where(p => p.Value.Owner == owner).Select(p => p.Key).ToArray();
            foreach (var id in removed)
            {
                _offered.Remove(id);
                if (_approveAll)
                {
                    // Auto-approvals are re-granted on the next offer; dropping them keeps the set bounded.
                    _approved.Remove(id);
                }
            }

            _version += removed.Length > 0 ? 1 : 0;
        }
    }

    public bool SetApproved(string perkId, bool approved)
    {
        lock (_gate)
        {
            var changed = approved ? _approved.Add(perkId) : _approved.Remove(perkId);
            _version++;
            return changed;
        }
    }

    public bool IsActive(string perkId)
    {
        lock (_gate)
        {
            return _offered.ContainsKey(perkId) && _approved.Contains(perkId);
        }
    }

    /// <summary>The plugin that offered <paramref name="perkId"/>, or <see langword="null"/>.</summary>
    public string? OwnerOf(string perkId)
    {
        lock (_gate)
        {
            return _offered.TryGetValue(perkId, out var entry) ? entry.Owner : null;
        }
    }

    public bool IsOwnedBy(string perkId, string owner)
    {
        lock (_gate)
        {
            return _offered.TryGetValue(perkId, out var entry) && entry.Owner == owner;
        }
    }

    /// <summary>All offered perks with owner and approval state (operator view).</summary>
    public IReadOnlyList<(PerkDescriptor Perk, string Owner, bool Approved)> All()
    {
        lock (_gate)
        {
            return [.. _offered.Values
                .OrderBy(v => v.Perk.Id, StringComparer.Ordinal)
                .Select(v => (v.Perk, v.Owner, _approved.Contains(v.Perk.Id)))];
        }
    }

    /// <summary>The perks players may currently choose from.</summary>
    public IReadOnlyList<PerkDescriptor> Active() => [.. All().Where(p => p.Approved).Select(p => p.Perk)];

    private const int MaxPerksPerOwner = 32;

    private static bool IsValid(PerkDescriptor perk)
        => perk.Id is not null && PerkId().IsMatch(perk.Id) &&
           perk.Name is { Length: > 0 and <= 40 } &&
           perk.Description is { Length: <= 160 };

    [GeneratedRegex("^[a-z][a-z0-9-]{0,31}$")]
    private static partial Regex PerkId();
}
