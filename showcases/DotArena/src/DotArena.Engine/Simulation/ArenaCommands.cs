namespace DotArena.Engine.Simulation;

public enum DotKind
{
    Human,
    Drifter,
    PluginBot
}

/// <summary>
/// Input to the simulation. Commands are queued from any thread and drained at the start of the next tick in
/// arrival order, so a recorded command log replays to an identical world.
/// </summary>
public abstract record ArenaCommand(string ActorId);

/// <summary>Adds a dot. The caller picks a unique id; a duplicate id is ignored.</summary>
public sealed record JoinCommand(string ActorId, string Name, DotKind Kind, string? ControllerId) : ArenaCommand(ActorId);

public sealed record LeaveCommand(string ActorId) : ArenaCommand(ActorId);

/// <summary>Movement intent: a direction that stays in effect until replaced. Zero stops.</summary>
public sealed record MoveCommand(string ActorId, double DirX, double DirY) : ArenaCommand(ActorId);

/// <summary>
/// Attack request. <see cref="Sequence"/> must increase per actor; a repeated or stale sequence is rejected
/// as a duplicate without any combat effect.
/// </summary>
public sealed record AttackCommand(string ActorId, string TargetId, long Sequence) : ArenaCommand(ActorId);

/// <summary>Requests a perk loadout. Applied immediately when out of combat, otherwise once the combat lock passes.</summary>
public sealed record LoadoutCommand(string ActorId, IReadOnlyList<string> Perks) : ArenaCommand(ActorId);

/// <summary>Forces every dot to recompute perk modifiers next tick (e.g. after a perk plugin disconnects).</summary>
public sealed record RecomputeModifiersCommand() : ArenaCommand("host");

/// <summary>Operator command: target number of host-native drifter bots.</summary>
public sealed record SetDriftersCommand(int Count) : ArenaCommand("operator");

/// <summary>Why an attack request had no combat effect.</summary>
public enum AttackRejection
{
    UnknownActor,
    ActorDead,
    SelfTarget,
    UnknownTarget,
    TargetDead,
    OutOfRange,
    CoolingDown,
    Duplicate
}

/// <summary>Something observable that happened during a tick.</summary>
public abstract record ArenaEvent;

public sealed record CombatResolved(
    string AttackerId,
    string DefenderId,
    bool AttackerWon,
    bool DefenderKilled,
    int X,
    int Y) : ArenaEvent;

public sealed record DotSpawned(string DotId, int X, int Y) : ArenaEvent;

public sealed record AttackRejected(string ActorId, string TargetId, AttackRejection Reason) : ArenaEvent;

public sealed record LoadoutChanged(string DotId, IReadOnlyList<string> Active, bool Deferred) : ArenaEvent;

/// <summary>A perk modifier threw or misbehaved; the engine used zero for it.</summary>
public sealed record PerkFault(string PerkId, string Message) : ArenaEvent;

/// <summary>Everything a tick produced, plus how long it took on the host.</summary>
public sealed record TickResult(int Tick, IReadOnlyList<ArenaEvent> Events, TimeSpan Duration, ArenaSnapshot Snapshot);
