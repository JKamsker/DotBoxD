using DotArena.Engine;
using DotArena.Tests.Engine.TestSupport;

namespace DotArena.Tests.Engine.Simulation;

public sealed class NearbyTests
{
    [Fact]
    public async Task Nearby_excludes_observer_and_dead_dots_and_sorts_nearest_first_with_ordinal_ties()
    {
        var h = await CreateAsync(ArenaHarness.Quiet);

        var nearby = h.World.Snapshot.Nearby("o", radius: 500);

        Assert.Equal(["a", "b", "c"], nearby.Select(d => d.Id));
    }

    [Fact]
    public async Task Radius_is_inclusive_and_clamped_to_max_sense_radius()
    {
        var h = await CreateAsync(ArenaHarness.Quiet);
        var snapshot = h.World.Snapshot;

        Assert.Equal(["a", "b"], snapshot.Nearby("o", radius: 100).Select(d => d.Id));
        Assert.Empty(snapshot.Nearby("o", radius: 99));
        Assert.Empty(snapshot.Nearby("o", radius: -50));
        // "far" sits at exactly MaxSenseRadius (600); "beyond" at 601 stays hidden however large the request.
        Assert.Equal(["a", "b", "c", "far"], snapshot.Nearby("o", radius: 600).Select(d => d.Id));
        Assert.Equal(["a", "b", "c", "far"], snapshot.Nearby("o", radius: int.MaxValue).Select(d => d.Id));
    }

    [Fact]
    public async Task Result_count_is_clamped_to_max_nearby_results()
    {
        var h = await CreateAsync(ArenaHarness.Quiet with { MaxNearbyResults = 2 });
        var snapshot = h.World.Snapshot;

        Assert.Equal(["a", "b"], snapshot.Nearby("o", radius: 600).Select(d => d.Id));
        Assert.Equal(["a", "b"], snapshot.Nearby("o", radius: 600, maxResults: 100).Select(d => d.Id));
        Assert.Equal(["a"], snapshot.Nearby("o", radius: 600, maxResults: 1).Select(d => d.Id));
        Assert.Empty(snapshot.Nearby("o", radius: 600, maxResults: -1));
    }

    [Fact]
    public async Task Unknown_observer_sees_nothing()
    {
        var h = await CreateAsync(ArenaHarness.Quiet);

        Assert.Empty(h.World.Snapshot.Nearby("ghost", radius: 600));
    }

    private static async Task<ArenaHarness> CreateAsync(ArenaConfig config)
    {
        var h = await ArenaHarness.CreateAsync(
            config,
            ("o", 1000, 1000, 100),
            ("b", 1100, 1000, 100), // distance 100, ties with "a"
            ("a", 1000, 1100, 100), // distance 100
            ("c", 1000, 800, 100), // distance 200
            ("far", 1600, 1000, 100), // distance 600
            ("beyond", 1000, 1601, 100), // distance 601
            ("dead", 1010, 1000, 100)); // distance 10, but dead
        h.Mutate("dead", dot =>
        {
            dot.Alive = false;
            dot.RespawnAtTick = int.MaxValue;
        });
        await h.StepAsync();
        return h;
    }
}
