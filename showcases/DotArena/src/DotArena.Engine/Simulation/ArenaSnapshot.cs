using System.Buffers;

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

/// <summary>Reads what a caller needs from a dot without copying the whole state.</summary>
public delegate T DotProjection<out T>(in DotState dot);

/// <summary>
/// The world as of the end of a tick. Published atomically by the simulation; readers (client projection, plugin
/// RPC, sandbox bindings) never lock and never observe a half-applied tick.
/// </summary>
public sealed class ArenaSnapshot
{
    private readonly Dictionary<string, int> _index;
    private readonly SpatialGrid _grid;
    private readonly DotState[] _dots;
    private readonly NearestFirst _nearestFirst;

    internal ArenaSnapshot(int tick, ArenaConfig config, DotState[] dots)
    {
        Tick = tick;
        Config = config;
        _dots = dots;
        _nearestFirst = new NearestFirst(dots);
        _index = new Dictionary<string, int>(dots.Length, StringComparer.Ordinal);
        for (var i = 0; i < dots.Length; i++)
        {
            _index[dots[i].Id] = i;
        }

        _grid = SpatialGrid.Build(dots, config.Width, config.Height, cellSize: 128, static d => d.Alive);
    }

    public int Tick { get; }

    public ArenaConfig Config { get; }

    public IReadOnlyList<DotState> Dots => _dots;

    public static ArenaSnapshot Empty(ArenaConfig config) => new(0, config, []);

    public bool TryGet(string id, out DotState state)
    {
        if (_index.TryGetValue(id, out var i))
        {
            state = _dots[i];
            return true;
        }

        state = default;
        return false;
    }

    /// <summary>Reads one dot through <paramref name="project"/>; false when there is no such dot.</summary>
    public bool TryRead<T>(string id, DotProjection<T> project, [System.Diagnostics.CodeAnalysis.MaybeNullWhen(false)] out T result)
    {
        if (_index.TryGetValue(id, out var i))
        {
            result = project(in _dots[i]);
            return true;
        }

        result = default;
        return false;
    }

    /// <summary>
    /// Living dots within <paramref name="radius"/> of <paramref name="observerId"/>, excluding the observer,
    /// nearest first with ties broken by ordinal id. Radius and count are clamped to the configured bounds.
    /// </summary>
    public IReadOnlyList<DotState> Nearby(string observerId, int radius, int? maxResults = null)
        => Nearby(observerId, radius, static (in DotState dot) => dot, maxResults);

    /// <summary>
    /// Like <see cref="Nearby(string, int, int?)"/>, but reads each dot through <paramref name="project"/>.
    /// </summary>
    public List<T> Nearby<T>(string observerId, int radius, DotProjection<T> project, int? maxResults = null)
    {
        if (!_index.TryGetValue(observerId, out var observer))
        {
            return [];
        }

        var r = Math.Clamp(radius, 0, Config.MaxSenseRadius);
        var cap = Math.Clamp(maxResults ?? Config.MaxNearbyResults, 0, Config.MaxNearbyResults);
        return Within(_dots[observer].X, _dots[observer].Y, r, cap, observerId, project);
    }

    /// <summary>Unclamped spatial query for host-internal use (client view culling).</summary>
    public IReadOnlyList<DotState> Within(int x, int y, int radius, int maxResults, string? excludeId = null)
        => Within(x, y, radius, maxResults, excludeId, static (in DotState dot) => dot);

    private List<T> Within<T>(int x, int y, int radius, int maxResults, string? excludeId, DotProjection<T> project)
    {
        // A dot's state is large, so the query sorts (distance, index) pairs and reads the state once at the end.
        var hits = ArrayPool<Hit>.Shared.Rent(_dots.Length);
        try
        {
            var count = Collect(x, y, radius, excludeId, hits);
            Array.Sort(hits, 0, count, _nearestFirst);
            count = Math.Min(maxResults, count);
            var result = new List<T>(count);
            for (var i = 0; i < count; i++)
            {
                result.Add(project(in _dots[hits[i].Index]));
            }

            return result;
        }
        finally
        {
            ArrayPool<Hit>.Shared.Return(hits);
        }
    }

    private int Collect(int x, int y, int radius, string? excludeId, Hit[] hits)
    {
        var count = 0;
        var radiusSq = (long)radius * radius;
        var (firstRow, lastRow) = _grid.Rows(y, radius);
        for (var row = firstRow; row <= lastRow; row++)
        {
            foreach (var i in _grid.CandidatesInRow(row, x, radius))
            {
                ref readonly var dot = ref _dots[i];
                var distSq = DistSq(x, y, dot.X, dot.Y);
                if (distSq <= radiusSq && !string.Equals(dot.Id, excludeId, StringComparison.Ordinal))
                {
                    hits[count++] = new Hit(distSq, i);
                }
            }
        }

        return count;
    }

    public static long DistSq(int x1, int y1, int x2, int y2)
    {
        long dx = x1 - x2;
        long dy = y1 - y2;
        return (dx * dx) + (dy * dy);
    }

    private readonly record struct Hit(long DistSq, int Index);

    private sealed class NearestFirst(DotState[] dots) : IComparer<Hit>
    {
        public int Compare(Hit a, Hit b)
            => a.DistSq != b.DistSq
                ? a.DistSq.CompareTo(b.DistSq)
                : string.CompareOrdinal(dots[a.Index].Id, dots[b.Index].Id);
    }
}
