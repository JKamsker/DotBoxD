namespace DotArena.Contracts;

/// <summary>Publicly observable state of a dot. Never carries power.</summary>
public sealed record DotPublicState(
    string Id,
    int X,
    int Y,
    bool Alive,
    bool CoolingDown,
    bool RecentlyFought,
    bool JustSpawned);

/// <summary>A bot's view of itself. Own power is fine to know; opponents' power is not.</summary>
public sealed record BotSelf(
    string Id,
    int X,
    int Y,
    int Power,
    bool Alive,
    bool CooldownReady,
    int AttackRange);

/// <summary>One bot's batched sensing result: itself plus the public state of nearby dots.</summary>
public sealed record BotSense(BotSelf Self, List<DotPublicState> Nearby);

/// <summary>
/// A movement/attack intent for one bot. <see cref="MoveX"/>/<see cref="MoveY"/> are a direction in
/// [-100, 100] the host normalizes; an empty <see cref="AttackTargetId"/> means "do not attack".
/// </summary>
public sealed record BotIntent(string BotId, int MoveX, int MoveY, string AttackTargetId);

/// <summary>
/// The output of the representative bot workload: per bot, the selected attack target and the nearest dot.
/// All three execution modes (per-entity RPC, batched RPC, pushdown) must produce identical selections.
/// </summary>
public sealed record BotSelection(
    string BotId,
    int SelfX,
    int SelfY,
    int Power,
    bool CooldownReady,
    int AttackRange,
    string TargetId,
    int TargetX,
    int TargetY,
    int TargetDistSq,
    int TargetPriority,
    string NearestId,
    int NearestX,
    int NearestY,
    int NearestDistSq,
    int NearbyCount);
