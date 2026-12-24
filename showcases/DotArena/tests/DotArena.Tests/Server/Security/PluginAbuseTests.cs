using DotArena.Contracts;
using DotArena.Contracts.Ipc;
using DotArena.Server.Plugins.Hosting;
using DotArena.Server.Plugins.Lifecycle;
using DotArena.Server.Plugins.Services;
using DotArena.Server.Plugins.State;

namespace DotArena.Tests.Server.Security;

// A buggy or hostile plugin may call the host as often as it likes and with any arguments. Each test pins one bound
// that keeps the host's work and memory independent of what the plugin sends.
public sealed class PluginAbuseTests
{
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    [Fact]
    public void Cost_guard_stops_a_plugin_only_after_consecutive_over_budget_samples()
    {
        var limits = new ArenaLimits { SandboxTimePerSecond = TimeSpan.FromMilliseconds(100), CostStrikes = 3 };
        var guard = new PluginCostGuard(limits);
        var total = TimeSpan.Zero;

        string? Sample(int ms, bool exempt = false)
        {
            total += TimeSpan.FromMilliseconds(ms);
            return guard.Observe(total, 0, Second, exempt);
        }

        Assert.Null(Sample(50));
        Assert.Null(Sample(500));
        Assert.Null(Sample(500));
        Assert.Null(Sample(50)); // back within budget: strikes reset
        Assert.Null(Sample(5_000, exempt: true)); // operator-requested benchmark
        Assert.Null(Sample(500));
        Assert.Null(Sample(500));
        Assert.Contains("over its sandbox budget", Sample(500), StringComparison.Ordinal);
    }

    [Fact]
    public void Cost_guard_catches_a_duty_cycle_that_never_strikes_three_times_in_a_row()
    {
        var guard = new PluginCostGuard(new ArenaLimits());
        var total = TimeSpan.Zero;
        string? reason = null;
        for (var second = 0; second < 20 && reason is null; second++)
        {
            // Two seconds hot, two seconds quiet: never three strikes in a row, but about 450 ms/s on average.
            total += TimeSpan.FromMilliseconds(second % 4 < 2 ? 900 : 0);
            reason = guard.Observe(total, 0, Second);
        }

        Assert.NotNull(reason);
        Assert.Contains("in the last", reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Cost_guard_counts_a_flood_of_failed_runs_as_over_budget()
    {
        var guard = new PluginCostGuard(new ArenaLimits { MaxFailuresPerSecond = 10, CostStrikes = 2 });

        Assert.Null(guard.Observe(TimeSpan.Zero, 50, Second));
        Assert.NotNull(guard.Observe(TimeSpan.Zero, 100, Second));
    }

    [Fact]
    public async Task Repeated_intents_are_coalesced_to_one_per_bot_until_the_next_tick()
    {
        var fixture = await SpawnedBotAsync();
        var botId = Assert.Single(fixture.Bots.Assignments("bots")).BotId;
        var owner = fixture.RpcWorld("bots", ServerFixture.AllPublic);

        for (var i = 0; i < 500; i++)
        {
            await owner.Bots.SubmitIntentsAsync([new BotIntent(botId, i % 100, 0, "a"), new BotIntent(botId, 0, 1, "")]);
        }

        Assert.Equal(1, fixture.Bots.PendingIntentCount);
        fixture.Bots.FlushIntents();
        Assert.Equal(0, fixture.Bots.PendingIntentCount);
    }

    [Fact]
    public async Task Sense_batch_ignores_repeated_ids()
    {
        var fixture = await SpawnedBotAsync();
        var botId = Assert.Single(fixture.Bots.Assignments("bots")).BotId;
        var owner = fixture.RpcWorld("bots", ServerFixture.AllPublic);

        var sensed = await owner.Bots.SenseBatchAsync([.. Enumerable.Repeat(botId, 5_000)], 300);

        Assert.Single(sensed);
    }

    [Fact]
    public async Task A_plugin_cannot_register_more_than_sixteen_bot_behaviors()
    {
        var fixture = await ServerFixture.CreateAsync(("a", 100, 100, 100));
        var accepted = 0;
        for (var batch = 0; batch < 3; batch++)
        {
            accepted += fixture.Bots.RegisterBehaviors(
                "bots", [.. Enumerable.Range(0, 16).Select(i => $"b{batch}-{i}")]);
        }

        Assert.Equal(16, accepted);
        Assert.Equal(1, fixture.Bots.RegisterBehaviors("bots", ["b0-0"])); // re-registering an owned one is fine
        fixture.Bots.RemoveOwner("bots");
        Assert.Empty(fixture.Bots.Desired());
    }

    [Fact]
    public async Task A_stopped_plugins_bot_behaviors_cannot_be_taken_over()
    {
        var fixture = await ServerFixture.CreateAsync(("a", 100, 100, 100));
        fixture.Bots.SetDesired("hunter", 1);
        Assert.Equal(1, fixture.Bots.RegisterBehaviors("bots", ["hunter"]));
        fixture.Bots.RemoveOwner("bots");   // stopped, crashed, quarantined or restarting

        Assert.Equal(0, fixture.Bots.RegisterBehaviors("intruder", ["hunter"]));
        await fixture.Harness.StepAsync();
        Assert.Empty(fixture.Bots.Assignments("intruder"));
        Assert.Equal(1, fixture.Bots.RegisterBehaviors("bots", ["hunter"]));
    }

    [Fact]
    public async Task Registry_keeps_only_known_sensing_modes_and_rate_limits_log_lines()
    {
        var fixture = await ServerFixture.CreateAsync(("a", 100, 100, 100));
        var registry = new ArenaRegistryService(new PluginGrants("bots", [ArenaCapabilities.BotIntent]), fixture.Services, new UiPanelRegistry(fixture.Perks));

        await registry.ReportSensingAsync(new SensingReport(999, 1, 1, 1, 1, 1, 1));
        await registry.ReportSensingAsync(new SensingReport(SensingModes.BatchedRpc, 1, 1, 1, 1, 1, 1));
        for (var i = 0; i < 200; i++)
        {
            await registry.ReportLogAsync("spam " + i);
        }

        Assert.Equal([SensingModes.BatchedRpc], fixture.Metrics.LiveSensing.Keys);
        Assert.InRange(fixture.Metrics.PluginLog.Snapshot().Length, 1, 20);
    }

    [Fact]
    public async Task Only_a_bot_plugin_can_finish_a_comparison_and_resume_the_world()
    {
        var fixture = await SpawnedBotAsync();
        var id = fixture.Bots.RequestComparison();

        fixture.Bots.CompleteComparison("perks", id, []);
        Assert.True(fixture.Gate.IsPaused);

        fixture.Bots.CompleteComparison("bots", id, []);
        Assert.False(fixture.Gate.IsPaused);
    }

    private static async Task<ServerFixture> SpawnedBotAsync()
    {
        var fixture = await ServerFixture.CreateAsync(("a", 100, 100, 100));
        fixture.Bots.SetDesired("hunter", 1);
        fixture.Bots.RegisterBehaviors("bots", ["hunter"]);
        await fixture.Harness.StepAsync();
        return fixture;
    }
}
