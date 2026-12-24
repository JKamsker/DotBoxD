using DotArena.Engine;
using DotArena.Engine.Simulation;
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

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task Nearby_matches_a_full_scan_of_a_crowded_world(int seed)
    {
        var rng = new Random(seed);
        // Coordinates on a coarse lattice give many equal distances, and cover grid cell borders and world edges.
        var dots = Enumerable.Range(0, 300).Select(i => ("p" + i, rng.Next(0, 21) * 64, rng.Next(0, 21) * 64, 100)).ToArray();
        var snapshot = (await ArenaHarness.CreateAsync(ArenaHarness.Quiet with { MaxNearbyResults = 1000 }, dots)).World.Snapshot;

        foreach (var observer in snapshot.Dots.Take(60))
        {
            foreach (var radius in new[] { 0, 64, 200, 600 })
            {
                var expected = snapshot.Dots
                    .Where(d => d.Alive && d.Id != observer.Id &&
                        ArenaSnapshot.DistSq(observer.X, observer.Y, d.X, d.Y) <= (long)radius * radius)
                    .OrderBy(d => ArenaSnapshot.DistSq(observer.X, observer.Y, d.X, d.Y))
                    .ThenBy(d => d.Id, StringComparer.Ordinal)
                    .Select(d => d.Id)
                    .ToArray();

                Assert.Equal(expected, snapshot.Nearby(observer.Id, radius).Select(d => d.Id));
                Assert.Equal(expected, snapshot.Nearby(observer.Id, radius, static (in DotState d) => d.Id));
            }
        }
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
