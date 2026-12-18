using DotArena.Engine.Rules;

namespace DotArena.Tests.Engine.TestSupport;

/// <summary>A scripted <see cref="IPerkRules"/>: fixed deltas per perk id, optional faults, revocable availability.</summary>
internal sealed class FakePerkRules : IPerkRules
{
    private readonly Dictionary<string, FakePerk> _perks = new(StringComparer.Ordinal);

    public HashSet<string> Revoked { get; } = new(StringComparer.Ordinal);

    public List<CombatQuery> CombatQueries { get; } = [];

    /// <summary>Simulates the host's per-tick perk budget being spent.</summary>
    public bool OutOfBudget { get; set; }

    /// <summary>Perks whose provider has used up its own share of the tick.</summary>
    public HashSet<string> OutOfBudgetPerks { get; } = new(StringComparer.Ordinal);

    public int StatEvaluations { get; private set; }

    /// <summary>Perks whose provider runs out of budget while this one is being evaluated.</summary>
    public HashSet<string> ExhaustedBy { get; } = new(StringComparer.Ordinal);

    public bool HasBudget(string perkId) => !OutOfBudget && !OutOfBudgetPerks.Contains(perkId);

    public FakePerkRules Add(
        string id,
        StatDelta stats = default,
        CombatDelta asAttacker = default,
        CombatDelta asDefender = default,
        bool throws = false)
    {
        _perks[id] = new FakePerk(stats, asAttacker, asDefender, throws);
        return this;
    }

    public bool IsAvailable(string perkId) => _perks.ContainsKey(perkId) && !Revoked.Contains(perkId);

    public ValueTask<StatDelta> EvaluateStatsAsync(StatQuery query, CancellationToken cancellationToken)
    {
        StatEvaluations++;
        if (ExhaustedBy.Contains(query.PerkId))
        {
            OutOfBudgetPerks.Add(query.PerkId);
        }

        var perk = _perks[query.PerkId];
        if (perk.Throws)
        {
            throw new InvalidOperationException("stat fault in " + query.PerkId);
        }

        return ValueTask.FromResult(perk.Stats);
    }

    public ValueTask<CombatDelta> EvaluateCombatAsync(CombatQuery query, CancellationToken cancellationToken)
    {
        CombatQueries.Add(query);
        var perk = _perks[query.PerkId];
        if (perk.Throws)
        {
            return ValueTask.FromException<CombatDelta>(new InvalidOperationException("combat fault in " + query.PerkId));
        }

        return ValueTask.FromResult(query.IsAttacker ? perk.AsAttacker : perk.AsDefender);
    }

    private sealed record FakePerk(StatDelta Stats, CombatDelta AsAttacker, CombatDelta AsDefender, bool Throws);
}
