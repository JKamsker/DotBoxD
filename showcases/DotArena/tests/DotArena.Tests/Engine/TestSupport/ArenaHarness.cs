using DotArena.Engine;
using DotArena.Engine.Rules;
using DotArena.Engine.Simulation;

namespace DotArena.Tests.Engine.TestSupport;

/// <summary>
/// Drives an <see cref="ArenaWorld"/> tick by tick for tests. Uses the internal
/// <see cref="ArenaWorld.MutateDotForTest"/> seam to pin positions and power, since spawns are random.
/// </summary>
internal sealed class ArenaHarness
{
    private long _sequence;

    public ArenaHarness(ArenaConfig? config = null, IPerkRules? perks = null)
    {
        Perks = perks;
        World = new ArenaWorld(config ?? Quiet, perks);
    }

    /// <summary>No drifters and no passive growth, so powers only change through combat.</summary>
    public static ArenaConfig Quiet { get; } = new() { Drifters = 0, GrowthPerSecond = 0 };

    public ArenaWorld World { get; }

    public IPerkRules? Perks { get; }

    public ArenaConfig Config => World.Config;

    public int Tick => World.Snapshot.Tick;

    /// <summary>A <see cref="Quiet"/> world whose human dots joined on tick 1 and were then pinned in place.</summary>
    public static Task<ArenaHarness> CreateAsync(params (string Id, int X, int Y, int Power)[] dots)
        => CreateAsync(Quiet, dots);

    public static Task<ArenaHarness> CreateAsync(ArenaConfig config, params (string Id, int X, int Y, int Power)[] dots)
        => CreateAsync(config, perks: null, dots);

    public static async Task<ArenaHarness> CreateAsync(
        ArenaConfig config,
        IPerkRules? perks,
        params (string Id, int X, int Y, int Power)[] dots)
    {
        var h = new ArenaHarness(config, perks);
        await h.JoinAsync([.. dots.Select(d => d.Id)]);
        foreach (var (id, x, y, power) in dots)
        {
            h.Place(id, x, y, power);
        }

        return h;
    }

    public async Task<TickResult> StepAsync(params ArenaCommand[] commands)
    {
        foreach (var command in commands)
        {
            World.Enqueue(command);
        }

        return await World.StepAsync();
    }

    /// <summary>Steps without commands until the last completed tick is <paramref name="tick"/>.</summary>
    public async Task<List<ArenaEvent>> StepUntilAsync(int tick)
    {
        var events = new List<ArenaEvent>();
        while (Tick < tick)
        {
            var result = await World.StepAsync();
            events.AddRange(result.Events);
        }

        return events;
    }

    /// <summary>Joins human dots in one tick.</summary>
    public Task<TickResult> JoinAsync(params string[] ids)
        => StepAsync([.. ids.Select(id => new JoinCommand(id, id, DotKind.Human, ControllerId: "c-" + id))]);

    /// <summary>An attack with a fresh, increasing sequence number.</summary>
    public AttackCommand Attack(string actorId, string targetId) => new(actorId, targetId, ++_sequence);

    public void Place(string id, double x, double y, int power)
        => World.MutateDotForTest(id, dot =>
        {
            dot.X = x;
            dot.Y = y;
            dot.Power = power;
        });

    public void Mutate(string id, Action<Dot> mutate) => World.MutateDotForTest(id, mutate);

    public DotState Dot(string id)
    {
        Assert.True(World.Snapshot.TryGet(id, out var state), "dot not in snapshot: " + id);
        return state;
    }

    /// <summary>Alive with the given power and no trace of combat (no cooldown, not recently fought).</summary>
    public void AssertUntouched(string id, int power)
    {
        var dot = Dot(id);
        Assert.True(dot.Alive);
        Assert.Equal(power, dot.Power);
        Assert.False(dot.CoolingDown);
        Assert.False(dot.RecentlyFought);
    }

    public static AttackRejected SingleRejection(TickResult result)
        => Assert.Single(result.Events.OfType<AttackRejected>());

    public static CombatResolved SingleCombat(TickResult result)
        => Assert.Single(result.Events.OfType<CombatResolved>());
}
