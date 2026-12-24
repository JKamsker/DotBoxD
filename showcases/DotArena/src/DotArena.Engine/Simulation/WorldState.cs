namespace DotArena.Engine.Simulation;

/// <summary>The mutable world shared by the per-tick systems. Single-threaded by construction.</summary>
internal sealed class WorldState
{
    private readonly Dictionary<string, Dot> _byId = new(StringComparer.Ordinal);

    public WorldState(ArenaConfig config)
    {
        Config = config;
        Random = new Random(config.Seed);
    }

    public ArenaConfig Config { get; }

    /// <summary>The world's only randomness source. Seeded, so runs are reproducible.</summary>
    public Random Random { get; }

    public int Tick { get; set; }

    /// <summary>Insertion-ordered dots; every system iterates in this order for determinism.</summary>
    public List<Dot> Dots { get; } = [];

    public Dot? Find(string id) => _byId.GetValueOrDefault(id);

    public bool Add(Dot dot)
    {
        if (!_byId.TryAdd(dot.Id, dot))
        {
            return false;
        }

        Dots.Add(dot);
        return true;
    }

    public bool Remove(string id)
    {
        if (!_byId.Remove(id, out var dot))
        {
            return false;
        }

        Dots.Remove(dot);
        return true;
    }

    public void Spawn(Dot dot)
    {
        dot.X = Random.Next(20, Config.Width - 20);
        dot.Y = Random.Next(20, Config.Height - 20);
        dot.Power = Random.Next(Config.StartPowerMin, Config.StartPowerMax + 1);
        dot.GrowthMilli = 0;
        dot.Alive = true;
        dot.SpawnTick = Tick;
        dot.CooldownUntilTick = Tick;
        dot.LastCombatTick = int.MinValue / 2;
        dot.Modifiers = default;
        dot.RefreshAnchorX = dot.X;
        dot.RefreshAnchorY = dot.Y;
        dot.Stationary = false;
        dot.StatsDirty = true;
        if (dot.PendingLoadout is { } pending)
        {
            dot.Loadout = pending;
            dot.PendingLoadout = null;
        }
    }

    public int EffectiveSpeed(Dot dot)
        => Scale(Config.BaseSpeed, Config.SpeedBounds.Clamp(dot.Modifiers.SpeedPercent));

    public int EffectiveRange(Dot dot)
        => Scale(Config.AttackRange, Config.RangeBounds.Clamp(dot.Modifiers.RangePercent));

    public int EffectiveGrowthMilliPerSecond(Dot dot)
        => Scale(Config.GrowthPerSecond * 1000, Config.GrowthBounds.Clamp(dot.Modifiers.GrowthPercent));

    public int EffectiveCooldownTicks(Dot dot)
    {
        var ms = Scale(Config.CooldownMs, Config.CooldownBounds.Clamp(dot.Modifiers.CooldownPercent));
        return Config.Ticks(Math.Max(Config.MinCooldownMs, ms));
    }

    private static int Scale(int value, int percent) => (int)((long)value * (100 + percent) / 100);
}
