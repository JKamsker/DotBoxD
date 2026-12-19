namespace DotArena.Engine.Simulation;

/// <summary>
/// Immutable host-side view of one dot at the end of a tick. It contains hidden <see cref="Power"/>, so it must
/// never be serialized to a client or plugin as-is; the host's projection layer decides what each viewer sees.
/// </summary>
public readonly record struct DotState(
    string Id,
    string Name,
    DotKind Kind,
    string? ControllerId,
    int X,
    int Y,
    int Power,
    bool Alive,
    bool CoolingDown,
    bool RecentlyFought,
    bool JustSpawned,
    int CooldownRemainingTicks,
    int CooldownTotalTicks,
    int RespawnRemainingTicks,
    int AttackRange,
    int Speed,
    int GrowthMilliPerSecond,
    IReadOnlyList<string> Loadout,
    IReadOnlyList<string>? PendingLoadout);

/// <summary>
/// The world as of the end of a tick. Published atomically by the simulation; readers (client projection, plugin
/// RPC, sandbox bindings) never lock and never observe a half-applied tick.
/// </summary>
public sealed class ArenaSnapshot
{
    private readonly Dictionary<string, int> _index;
    private readonly SpatialGrid _grid;

    internal ArenaSnapshot(int tick, ArenaConfig config, DotState[] dots)
    {
        Tick = tick;
        Config = config;
        Dots = dots;
        _index = new Dictionary<string, int>(dots.Length, StringComparer.Ordinal);
        for (var i = 0; i < dots.Length; i++)
        {
            _index[dots[i].Id] = i;
        }

        _grid = SpatialGrid.Build(dots, config.Width, config.Height, cellSize: 128, static d => d.Alive);
    }

    public int Tick { get; }

    public ArenaConfig Config { get; }

    public IReadOnlyList<DotState> Dots { get; }

    public static ArenaSnapshot Empty(ArenaConfig config) => new(0, config, []);

    public bool TryGet(string id, out DotState state)
    {
        if (_index.TryGetValue(id, out var i))
        {
            state = Dots[i];
            return true;
        }

        state = default;
        return false;
    }

    /// <summary>
    /// Living dots within <paramref name="radius"/> of <paramref name="observerId"/>, excluding the observer,
    /// nearest first with ties broken by ordinal id. Radius and count are clamped to the configured bounds.
    /// </summary>
    public IReadOnlyList<DotState> Nearby(string observerId, int radius, int? maxResults = null)
    {
        if (!TryGet(observerId, out var observer))
        {
            return [];
        }

        var r = Math.Clamp(radius, 0, Config.MaxSenseRadius);
        var cap = Math.Clamp(maxResults ?? Config.MaxNearbyResults, 0, Config.MaxNearbyResults);
        return Within(observer.X, observer.Y, r, cap, observerId);
    }

    /// <summary>Unclamped spatial query for host-internal use (client view culling).</summary>
    public IReadOnlyList<DotState> Within(int x, int y, int radius, int maxResults, string? excludeId = null)
    {
        var found = new List<(long DistSq, DotState Dot)>();
        var radiusSq = (long)radius * radius;
        foreach (var i in _grid.Candidates(x, y, radius))
        {
            var dot = Dots[i];
            if (excludeId is not null && string.Equals(dot.Id, excludeId, StringComparison.Ordinal))
            {
                continue;
            }

            var distSq = DistSq(x, y, dot.X, dot.Y);
            if (distSq <= radiusSq)
            {
                found.Add((distSq, dot));
            }
        }

        found.Sort(static (a, b) => a.DistSq != b.DistSq
            ? a.DistSq.CompareTo(b.DistSq)
            : string.CompareOrdinal(a.Dot.Id, b.Dot.Id));
        var count = Math.Min(maxResults, found.Count);
        var result = new DotState[count];
        for (var i = 0; i < count; i++)
        {
            result[i] = found[i].Dot;
        }

        return result;
    }

    public static long DistSq(int x1, int y1, int x2, int y2)
    {
        long dx = x1 - x2;
        long dy = y1 - y2;
        return (dx * dx) + (dy * dy);
    }
}
