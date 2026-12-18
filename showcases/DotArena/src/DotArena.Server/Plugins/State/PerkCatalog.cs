using System.Text.RegularExpressions;
using DotArena.Contracts.Ipc;

namespace DotArena.Server.Plugins.State;

/// <summary>
/// Perks offered by plugins and approved by the operator. A perk is <i>active</i> only while its owning plugin
/// is connected and the perk is approved; the engine asks <see cref="IsActive"/> before every evaluation, so a
/// revoked perk or a disconnected plugin stops affecting the game on the very next tick. A perk the operator
/// revoked stays revoked until the operator approves it again: neither a new offer nor a plugin restart brings it
/// back, even when every offered perk is otherwise approved automatically.
/// </summary>
public sealed partial class PerkCatalog
{
    private readonly object _gate = new();
    private readonly Dictionary<string, (string Owner, PerkDescriptor Perk)> _offered = new(StringComparer.Ordinal);
    private readonly HashSet<string> _approved;
    private readonly HashSet<string> _revoked = new(StringComparer.Ordinal);
    private readonly bool _approveAll;
    private readonly NameClaims _claims;
    private int _version;

    /// <summary>Creates the catalog. A perk id belongs to one plugin for the host's lifetime.</summary>
    /// <param name="approvedPerks">Perk ids the operator pre-approves; <c>*</c> approves every offered perk.</param>
    /// <param name="reserved">Perk ids that only the named plugin may offer (perk id to plugin name).</param>
    public PerkCatalog(IEnumerable<string> approvedPerks, IEnumerable<KeyValuePair<string, string>>? reserved = null)
    {
        _approved = new HashSet<string>(approvedPerks, StringComparer.Ordinal);
        _approveAll = _approved.Remove("*");
        _claims = new NameClaims(reserved, MaxPerksPerOwner);
    }

    /// <summary>Changes whenever the active perk list changes (clients resend the catalog).</summary>
    public int Version => Volatile.Read(ref _version);

    public int Offer(string owner, IReadOnlyList<PerkDescriptor> perks)
    {
        var accepted = 0;
        var changed = false;
        lock (_gate)
        {
            // A perk id belongs to one plugin for the host's lifetime, and a plugin claims at most MaxPerksPerOwner ids.
            foreach (var perk in perks.Take(MaxPerksPerOwner))
            {
                if (!IsValid(perk) || !_claims.TryClaim(perk.Id, owner))
                {
                    continue;
                }

                var isNew = !_offered.TryGetValue(perk.Id, out var existing);
                changed |= isNew || existing.Perk != perk;
                _offered[perk.Id] = (owner, perk);
                if (_approveAll && !_revoked.Contains(perk.Id))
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
            // Only ids a plugin offered are remembered, so the set cannot grow past the catalog's own id space.
            if (approved)
            {
                _revoked.Remove(perkId);
            }
            else if (_claims.IsClaimed(perkId))
            {
                _revoked.Add(perkId);
            }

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

    /// <summary>How many plugins currently provide at least one active perk.</summary>
    public int ActiveOwners()
    {
        lock (_gate)
        {
            return _offered.Where(p => _approved.Contains(p.Key)).Select(p => p.Value.Owner).Distinct(StringComparer.Ordinal).Count();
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

    private static bool IsValid(PerkDescriptor? perk)
        => perk?.Id is not null && PerkId().IsMatch(perk.Id) &&
           perk.Name is { Length: > 0 and <= 40 } &&
           perk.Description is { Length: <= 160 };

    // \z, not $: in .NET "$" also matches before a final newline, which would let "armor\n" pass as a second id that
    // reads exactly like "armor" in the operator table.
    [GeneratedRegex(@"^[a-z][a-z0-9-]{0,31}\z")]
    private static partial Regex PerkId();
}
