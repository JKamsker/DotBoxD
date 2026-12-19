namespace DotArena.Contracts.Hooks;

/// <summary>
/// Asked for one (dot, equipped perk) pair whenever the host refreshes a dot's stat modifiers. A perk plugin
/// registers a sandboxed result handler filtered to its own <see cref="PerkId"/>; the host fires the hook once per
/// equipped perk, so a handler never sees (or overrides) another perk's answer.
/// <para>The context carries only observable or self-owned facts. It deliberately has no opponent power.</para>
/// </summary>
[Hook("arena.perk.stats", typeof(PerkStatsResult))]
public sealed record PerkStatsContext(
    string PerkId,
    string DotId,
    int TicksAlive,
    int TicksSinceCombat,
    bool Stationary);

/// <summary>
/// Stat deltas in percentage points, composed additively by the host across a dot's loadout and then clamped
/// to configured bounds. <c>Success = false</c> means "this perk has nothing to say" (treated as all zero).
/// </summary>
[HookResult]
public readonly partial record struct PerkStatsResult(
    bool Success,
    string? Reason,
    int SpeedPercent,
    int GrowthPercent,
    int CooldownPercent,
    int RangePercent) : IHookResult;

/// <summary>
/// Asked once per equipped perk of each combatant after the host has selected the outcome (raw power comparison).
/// Perks only adjust the <i>result rates</i>; they never change who wins, never see power values, and cannot skip
/// the host's validation, ownership checks or cooldown.
/// </summary>
[Hook("arena.perk.combat", typeof(PerkCombatResult))]
public sealed record PerkCombatContext(
    string PerkId,
    bool IsAttacker,
    bool AttackerWon);

/// <summary>
/// Combat rate deltas in percentage points: the failed attacker's penalty, the damage a surviving defender
/// takes, and the kill reward. The host sums them across both combatants' loadouts and clamps the final rates.
/// </summary>
[HookResult]
public readonly partial record struct PerkCombatResult(
    bool Success,
    string? Reason,
    int AttackerPenaltyPoints,
    int DefenderDamagePoints,
    int KillRewardPoints) : IHookResult;
