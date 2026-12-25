using DotArena.Contracts;
using DotArena.Contracts.Ipc;
using DotArena.Plugins.Bots.Sensing;
using DotArena.Server.Game;
using DotArena.Server.Operator;
using DotArena.Server.Plugins.State;

namespace DotArena.Tests.Server.Bots;

/// <summary>
/// The sensing modes a worker can run without a server extension select the same targets and count the calls they
/// make. (Pushdown needs an installed kernel; the smoke run compares all modes.)
/// </summary>
public sealed class SensorsTests
{
    private const int Radius = 400;

    [Fact]
    public async Task Direct_modes_select_the_same_targets()
    {
        var (world, ids) = await WorldAsync();

        var simple = await Sensors.RunAsync(world, SensingModes.PerEntityRpc, ids, Radius);
        var tuned = await Sensors.RunAsync(world, SensingModes.TunedPerEntityRpc, ids, Radius);
        var batched = await Sensors.RunAsync(world, SensingModes.BatchedRpc, ids, Radius);

        Assert.Equal(ids, simple.Selections.Select(s => s.BotId));
        Assert.Contains(simple.Selections, s => s.TargetId.Length > 0);
        Assert.Equal(simple.Selections, tuned.Selections);
        Assert.Equal(simple.Selections, batched.Selections);
    }

    [Fact]
    public async Task Tuned_client_reads_each_nearby_dot_once()
    {
        var (world, ids) = await WorldAsync();

        var simple = await Sensors.RunAsync(world, SensingModes.PerEntityRpc, ids, Radius);
        var tuned = await Sensors.RunAsync(world, SensingModes.TunedPerEntityRpc, ids, Radius);
        var batched = await Sensors.RunAsync(world, SensingModes.BatchedRpc, ids, Radius);

        // Two bots and two others, all in range of each other: three neighbours per bot, four different dots in all.
        Assert.Equal(2 * (2 + 3), simple.RoundTrips);
        Assert.Equal((2 * 2) + 4, tuned.RoundTrips);
        Assert.Equal(1, batched.RoundTrips);
    }

    [Fact]
    public async Task Calls_over_the_limit_wait_for_a_free_place()
    {
        var limit = new CallLimit(2);
        var running = 0;
        var most = 0;

        var answers = await Task.WhenAll(Enumerable.Range(0, 20).Select(i => limit.RunAsync(async () =>
        {
            lock (limit)
            {
                most = Math.Max(most, ++running);
            }

            await Task.Delay(5);
            lock (limit)
            {
                running--;
            }

            return i;
        })));

        Assert.Equal(Enumerable.Range(0, 20), answers);
        Assert.Equal(2, most);
    }

    [Fact]
    public void Comparison_gets_more_time_over_a_slow_link()
    {
        static TimeSpan TimeAt(int pingMs) => new BotDirector(null!, new SimulationGate(), new ArenaMetrics())
        {
            WorkerPing = TimeSpan.FromMilliseconds(pingMs)
        }.ComparisonTime;

        Assert.Equal(TimeSpan.FromSeconds(30), TimeAt(0));
        // Eleven passes with at least seven round trips each.
        Assert.True(TimeAt(200) >= TimeSpan.FromSeconds(30 + (0.2 * 11 * 7)));
    }

    [Fact]
    public async Task Comparison_results_that_arrive_after_the_pause_do_not_count()
    {
        var fixture = await ServerFixture.CreateAsync(("a", 100, 100, 100));
        fixture.Bots.RegisterBehaviors("bots", ["hunter"]);
        var reports = SensingModes.All.Select(mode => new SensingReport(mode, 1, 1, 1, 1, 1, 1)).ToArray();
        var id = fixture.Bots.RequestComparison();
        fixture.Gate.Resume();

        fixture.Bots.CompleteComparison("bots", id, reports);

        Assert.StartsWith("failed", fixture.Metrics.LastComparison!.Status, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Comparison_needs_every_mode()
    {
        var fixture = await ServerFixture.CreateAsync(("a", 0, 0, 10));
        fixture.Bots.RegisterBehaviors("bots", ["hunter"]);
        var reports = SensingModes.All.Select(mode => new SensingReport(mode, 1, 1, 1, 1, 1, 7)).ToArray();

        fixture.Bots.CompleteComparison("bots", fixture.Bots.RequestComparison(), reports[1..]);
        Assert.StartsWith("failed", fixture.Metrics.LastComparison!.Status, StringComparison.Ordinal);

        fixture.Bots.CompleteComparison("bots", fixture.Bots.RequestComparison(), reports);
        Assert.Contains("identical", fixture.Metrics.LastComparison!.Status, StringComparison.Ordinal);
    }

    /// <summary>Two bots of the "bots" plugin and two other dots, all within <see cref="Radius"/> of each other.</summary>
    private static async Task<(IArenaWorld World, string[] BotIds)> WorldAsync()
    {
        var fixture = await ServerFixture.CreateAsync(("near", 60, 0, 10), ("far", 0, 90, 10));
        fixture.Bots.SetDesired("hunter", 2);
        fixture.Bots.RegisterBehaviors("bots", ["hunter"]);
        await fixture.Harness.StepAsync();
        var ids = fixture.Bots.Assignments("bots").Select(a => a.BotId).ToArray();
        fixture.Harness.Place(ids[0], 0, 0, 10);
        fixture.Harness.Place(ids[1], 120, 90, 10);
        await fixture.Harness.StepAsync();
        return (fixture.RpcWorld("bots", ServerFixture.AllPublic), ids);
    }
}
