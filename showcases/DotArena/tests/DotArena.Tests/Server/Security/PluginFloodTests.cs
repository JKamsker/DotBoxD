using DotArena.Contracts;
using DotArena.Server.Operator;
using DotArena.Server.Plugins.Hosting;
using DotArena.Server.Plugins.Services;
using DotArena.Server.Plugins.State;

namespace DotArena.Tests.Server.Security;

// Plugin text and plugin call rates reach host memory, the operator page and every player. Each test pins one bound
// that keeps that fan-out independent of what the plugin sends.
public sealed class PluginFloodTests
{
    [Fact]
    public void Operator_logs_cut_long_lines_and_rate_limit_each_source()
    {
        var log = new BoundedLog(40);
        log.Add("perks: " + new string('x', 1_000_000));
        for (var i = 0; i < 100; i++)
        {
            log.Add("perks: spam " + i);
        }

        log.Add("bots: still heard");

        var lines = log.Snapshot();
        Assert.All(lines, line => Assert.InRange(line.Length, 1, BoundedLog.MaxLineLength + 20));
        Assert.Equal(BoundedLog.LinesPerSecondPerSource + 1, lines.Length);
        Assert.Contains(lines, line => line.EndsWith("bots: still heard", StringComparison.Ordinal));
        Assert.True(log.Suppressed >= 100 - BoundedLog.LinesPerSecondPerSource);
    }

    [Fact]
    public void Denials_trim_a_plugin_supplied_operation()
    {
        var metrics = new ArenaMetrics();
        metrics.Deny("perks", "invoke " + new string('x', 16 * 1024 * 1024), "not owned");

        Assert.True(Assert.Single(metrics.Denials.Snapshot()).Length < 600);
    }

    [Fact]
    public void Re_offering_the_same_perks_does_not_resend_the_catalog()
    {
        var catalog = new PerkCatalog(["*"]);
        catalog.Offer("perks", [ServerFixture.Scanner]);
        var version = catalog.Version;

        for (var i = 0; i < 10; i++)
        {
            catalog.Offer("perks", [ServerFixture.Scanner]);
            catalog.Offer("perks", []);
        }

        Assert.Equal(version, catalog.Version);
        catalog.Offer("perks", [ServerFixture.Scanner with { Description = "changed" }]);
        Assert.NotEqual(version, catalog.Version);
    }

    [Fact]
    public async Task A_comparison_completes_once_and_never_lifts_an_operator_pause()
    {
        var fixture = await SpawnedBotAsync();
        Assert.False(fixture.Bots.IsComparing("bots"));
        fixture.Bots.CompleteComparison("bots", 0, []);

        var id = fixture.Bots.RequestComparison();
        Assert.True(fixture.Bots.IsComparing("bots"));
        Assert.False(fixture.Bots.IsComparing("perks"));
        fixture.Bots.CompleteComparison("bots", id, []);
        Assert.False(fixture.Gate.IsPaused);

        fixture.Gate.Pause("operator", TimeSpan.FromMinutes(1));
        fixture.Bots.CompleteComparison("bots", id, []);
        Assert.True(fixture.Gate.IsPaused);

        var next = fixture.Bots.RequestComparison();
        fixture.Gate.Pause("operator", TimeSpan.FromMinutes(1));
        fixture.Bots.CompleteComparison("bots", next, []);
        Assert.True(fixture.Gate.IsPaused);
    }

    [Fact]
    public async Task Only_a_plugin_granted_bot_intent_can_own_bot_behaviors()
    {
        var fixture = await ServerFixture.CreateAsync(("a", 100, 100, 100));
        var perks = Registry(fixture, "perks");

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => perks.OfferBotBehaviorsAsync(["hunter"]).AsTask());
        Assert.Equal(1, await Registry(fixture, "bots", ArenaCapabilities.BotIntent).OfferBotBehaviorsAsync(["hunter"]));
    }

    [Fact]
    public async Task Registry_offers_and_world_scans_are_rate_limited_per_plugin()
    {
        var fixture = await ServerFixture.CreateAsync(("a", 100, 100, 100));
        var registry = Registry(fixture, "perks", ArenaCapabilities.PerkOffer);
        for (var i = 0; i < ArenaRegistryService.OffersPerSecond; i++)
        {
            await registry.OfferPerksAsync([]);
        }

        await Assert.ThrowsAsync<InvalidOperationException>(() => registry.OfferPerksAsync([]).AsTask());

        // Another plugin keeps its own budget.
        Assert.Equal(0, await Registry(fixture, "other", ArenaCapabilities.PerkOffer).OfferPerksAsync([]));

        var scans = 0;
        while (scans <= ArenaRegistryService.ScansPerSecond * 2)
        {
            try
            {
                await registry.GetPerkHoldersAsync("scanner");
                scans++;
            }
            catch (InvalidOperationException)
            {
                break;
            }
        }

        Assert.InRange(scans, ArenaRegistryService.ScansPerSecond, ArenaRegistryService.ScansPerSecond * 2);
    }

    private static ArenaRegistryService Registry(ServerFixture fixture, string plugin, params string[] capabilities)
        => new(new PluginGrants(plugin, capabilities), fixture.Services, new UiPanelRegistry(fixture.Perks));

    private static async Task<ServerFixture> SpawnedBotAsync()
    {
        var fixture = await ServerFixture.CreateAsync(("a", 100, 100, 100));
        fixture.Bots.SetDesired("hunter", 1);
        fixture.Bots.RegisterBehaviors("bots", ["hunter"]);
        await fixture.Harness.StepAsync();
        return fixture;
    }
}
