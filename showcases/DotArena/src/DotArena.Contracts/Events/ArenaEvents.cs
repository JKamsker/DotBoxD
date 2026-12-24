using DotBoxD.Plugins.Indexing;

namespace DotArena.Contracts.Events;

/// <summary>
/// Published after every accepted attack. Plugins subscribe with lowered <c>Where</c>/<c>Select</c> chains that
/// run host-side, so only matching, projected values cross the process boundary. Carries no power values:
/// observers learn only what a player watching the arena would see.
/// </summary>
public sealed record CombatResolvedEvent(
    [property: EventIndexKey] string AttackerId,
    [property: EventIndexKey] string DefenderId,
    bool DefenderKilled,
    int X,
    int Y,
    int Tick);

/// <summary>Published when a dot (re)spawns.</summary>
public sealed record DotSpawnedEvent(string DotId, int X, int Y, int Tick);
