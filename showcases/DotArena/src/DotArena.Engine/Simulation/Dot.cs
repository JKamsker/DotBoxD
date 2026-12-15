using DotArena.Engine.Rules;

namespace DotArena.Engine.Simulation;

/// <summary>Mutable authoritative state of one dot. Owned by the simulation thread only.</summary>
internal sealed class Dot
{
    public Dot(string id, string name, DotKind kind, string? controllerId)
    {
        Id = id;
        Name = name;
        Kind = kind;
        ControllerId = controllerId;
    }

    public string Id { get; }
    public string Name { get; }
    public DotKind Kind { get; }
    public string? ControllerId { get; }

    public double X { get; set; }
    public double Y { get; set; }
    public double DirX { get; set; }
    public double DirY { get; set; }
    public int Power { get; set; }
    public int GrowthMilli { get; set; }
    public bool Alive { get; set; }
    public int SpawnTick { get; set; }
    public int RespawnAtTick { get; set; }
    public int CooldownUntilTick { get; set; }
    public int LastCombatTick { get; set; } = int.MinValue / 2;
    public long LastAttackSequence { get; set; } = long.MinValue;

    public string[] Loadout { get; set; } = [];
    public string[]? PendingLoadout { get; set; }
    public StatDelta Modifiers { get; set; }
    public double RefreshAnchorX { get; set; }
    public double RefreshAnchorY { get; set; }
    public bool Stationary { get; set; }
    public bool StatsDirty { get; set; }

    public bool CoolingDown(int tick) => tick < CooldownUntilTick;
}
