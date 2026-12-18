namespace DotArena.Engine.Rules;

/// <summary>Per-perk stat deltas in percentage points (summed across a loadout, then clamped).</summary>
public readonly record struct StatDelta(int SpeedPercent, int GrowthPercent, int CooldownPercent, int RangePercent)
{
    public static StatDelta Zero => default;

    public StatDelta Add(StatDelta other)
        => new(
            Saturate((long)SpeedPercent + other.SpeedPercent),
            Saturate((long)GrowthPercent + other.GrowthPercent),
            Saturate((long)CooldownPercent + other.CooldownPercent),
            Saturate((long)RangePercent + other.RangePercent));

    internal static int Saturate(long value) => (int)Math.Clamp(value, -10_000, 10_000);
}

/// <summary>Per-perk combat rate deltas in percentage points (summed across both loadouts, then clamped).</summary>
public readonly record struct CombatDelta(int AttackerPenaltyPoints, int DefenderDamagePoints, int KillRewardPoints)
{
    public static CombatDelta Zero => default;

    public CombatDelta Add(CombatDelta other)
        => new(
            StatDelta.Saturate((long)AttackerPenaltyPoints + other.AttackerPenaltyPoints),
            StatDelta.Saturate((long)DefenderDamagePoints + other.DefenderDamagePoints),
            StatDelta.Saturate((long)KillRewardPoints + other.KillRewardPoints));
}

/// <summary>What a perk may know when its stat modifier is evaluated. Never another dot's power.</summary>
public readonly record struct StatQuery(string PerkId, string DotId, int TicksAlive, int TicksSinceCombat, bool Stationary);

/// <summary>What a perk may know when its combat modifier is evaluated (after outcome selection).</summary>
public readonly record struct CombatQuery(string PerkId, bool IsAttacker, bool AttackerWon);

/// <summary>
/// The engine's extension seam for perks. The host implements it by firing DotBoxD result hooks into sandboxed
/// plugin logic. Implementations must be bounded and must not throw for a misbehaving plugin; the engine still
/// treats any exception as "no effect" so a faulty perk can never corrupt a tick.
/// </summary>
public interface IPerkRules
{
    /// <summary>Whether a perk id is installed and approved right now.</summary>
    bool IsAvailable(string perkId);

    /// <summary>Called once at the start of every tick, before any perk is evaluated.</summary>
    void BeginTick()
    {
    }

    /// <summary>
    /// Whether <paramref name="perkId"/> may still be evaluated this tick. When the host's per-tick budget for that
    /// perk's provider is spent, the engine keeps the current stat modifiers of the dots that hold it (refreshing
    /// them on a later tick) and leaves it out of the rest of this tick's fights, instead of stalling the tick. The
    /// budget is per provider, so one provider's slow perks never switch off another's.
    /// </summary>
    bool HasBudget(string perkId) => true;

    ValueTask<StatDelta> EvaluateStatsAsync(StatQuery query, CancellationToken cancellationToken);

    ValueTask<CombatDelta> EvaluateCombatAsync(CombatQuery query, CancellationToken cancellationToken);
}

/// <summary>The base game: no perks are available, all modifiers are zero.</summary>
public sealed class NoPerks : IPerkRules
{
    public static NoPerks Instance { get; } = new();

    public bool IsAvailable(string perkId) => false;

    public ValueTask<StatDelta> EvaluateStatsAsync(StatQuery query, CancellationToken cancellationToken)
        => ValueTask.FromResult(StatDelta.Zero);

    public ValueTask<CombatDelta> EvaluateCombatAsync(CombatQuery query, CancellationToken cancellationToken)
        => ValueTask.FromResult(CombatDelta.Zero);
}

/// <summary>Coarse relative strength used by Scanner hints: the host computes it; plugins never see power.</summary>
public static class StrengthBands
{
    public const int Weaker = -1;
    public const int Similar = 0;
    public const int Stronger = 1;

    /// <summary>Band of <paramref name="target"/> relative to <paramref name="observer"/> (within 15% is similar).</summary>
    public static int Compare(int observer, int target)
    {
        long o = Math.Max(1, observer);
        long t = Math.Max(0, target);
        if (t * 100 < o * 85)
        {
            return Weaker;
        }

        return t * 100 > o * 115 ? Stronger : Similar;
    }
}
