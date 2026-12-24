using DotArena.Contracts;
using DotArena.Engine.Simulation;
using DotArena.Server.Plugins.Hosting;
using DotArena.Server.Plugins.Services;

namespace DotArena.Tests.Server.Security;

public sealed class WorldAccessAuthorizationTests
{
    [Fact]
    public async Task Rpc_call_without_the_capability_is_denied_and_counted()
    {
        var fixture = await ServerFixture.CreateAsync(("a", 100, 100, 100), ("b", 150, 100, 90));
        var world = fixture.RpcWorld("perks", ArenaCapabilities.DotNearby);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await world.Dots.GetPublicAsync("b"));
        Assert.Equal(1, fixture.Metrics.DenialCount);
        Assert.Contains(fixture.Metrics.Denials.Snapshot(), line => line.Contains(ArenaCapabilities.DotPublic, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Exact_power_is_denied_even_when_the_configuration_lists_it()
    {
        var fixture = await ServerFixture.CreateAsync(("a", 100, 100, 100));
        var grants = new PluginGrants("evil", [ArenaCapabilities.ExactPower, ArenaCapabilities.DotHandle]);
        var world = new ArenaWorldAccess(fixture.Services, () => grants, countRpc: true);

        Assert.False(grants.Allows(ArenaCapabilities.ExactPower));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await world.Dots.Get("a").GetExactPowerAsync());
        Assert.Equal(1, fixture.Metrics.DenialCount);
    }

    [Fact]
    public async Task Public_state_never_carries_power()
    {
        var fixture = await ServerFixture.CreateAsync(("a", 100, 100, 100), ("b", 150, 100, 4321));
        var world = fixture.RpcWorld("bots", ServerFixture.AllPublic);

        var state = await world.Dots.GetPublicAsync("b");

        Assert.Equal(new DotPublicState("b", 150, 100, true, false, false, true), state);
        Assert.DoesNotContain("4321", state.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Sandbox_bindings_without_a_calling_plugin_deny_everything()
    {
        var fixture = await ServerFixture.CreateAsync(("a", 100, 100, 100));
        var world = new ArenaWorldAccess(fixture.Services, static () => CallerContext.Current, countRpc: false);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await world.Dots.NearbyAsync("a", 300));
        using (CallerContext.Enter(new PluginGrants("bots", [ArenaCapabilities.DotNearby])))
        {
            Assert.Empty(await world.Dots.NearbyAsync("a", 300));
        }
    }

    [Fact]
    public async Task Only_direct_rpc_calls_charge_their_host_time_to_the_plugin()
    {
        var fixture = await ServerFixture.CreateAsync(("a", 100, 100, 100));
        var sandbox = new ArenaWorldAccess(fixture.Services, static () => CallerContext.Current, countRpc: false);
        using (CallerContext.Enter(new PluginGrants("bots", ServerFixture.AllPublic)))
        {
            await sandbox.Dots.NearbyAsync("a", 300);
        }

        Assert.Equal(0, fixture.Metrics.For("bots").HostCallTicks);

        var rpc = fixture.RpcWorld("bots", ServerFixture.AllPublic);
        await rpc.Dots.NearbyAsync("a", 300);
        var afterSuccess = fixture.Metrics.For("bots").HostCallTicks;
        Assert.True(afterSuccess > 0);

        // A call that fails in its own work is still charged for the time it took.
        Assert.Throws<ArgumentException>(() => rpc.Dots.Get(""));
        Assert.True(fixture.Metrics.For("bots").HostCallTicks > afterSuccess);
    }

    [Fact]
    public async Task Bots_can_only_read_and_steer_their_own_bots()
    {
        var fixture = await ServerFixture.CreateAsync(("a", 100, 100, 100));
        fixture.Bots.SetDesired("hunter", 1);
        Assert.Equal(1, fixture.Bots.RegisterBehaviors("bots", ["hunter"]));
        await fixture.Harness.StepAsync();
        var botId = Assert.Single(fixture.Bots.Assignments("bots")).BotId;

        var owner = fixture.RpcWorld("bots", ServerFixture.AllPublic);
        var stranger = fixture.RpcWorld("other", ServerFixture.AllPublic);

        Assert.True((await owner.Bots.GetSelfAsync(botId)).Alive);
        Assert.False((await stranger.Bots.GetSelfAsync(botId)).Alive);
        Assert.Equal(0, (await stranger.Bots.GetSelfAsync(botId)).Power);
        Assert.Empty(await stranger.Bots.SenseBatchAsync([botId], 300));
        Assert.Equal(0, await stranger.Bots.SubmitIntentsAsync([new BotIntent(botId, 100, 0, "a")]));
        Assert.Equal(1, await owner.Bots.SubmitIntentsAsync([new BotIntent(botId, 100, 0, "")]));
    }

    [Fact]
    public async Task Disconnecting_the_owner_despawns_its_bots()
    {
        var fixture = await ServerFixture.CreateAsync(("a", 100, 100, 100));
        fixture.Bots.SetDesired("coward", 3);
        fixture.Bots.RegisterBehaviors("bots", ["coward"]);
        await fixture.Harness.StepAsync();
        Assert.Equal(3, fixture.Harness.World.Snapshot.Dots.Count(d => d.Kind == DotKind.PluginBot));

        fixture.Bots.RemoveOwner("bots");
        await fixture.Harness.StepAsync();

        Assert.Empty(fixture.Bots.Assignments("bots"));
        Assert.DoesNotContain(fixture.Harness.World.Snapshot.Dots, d => d.Kind == DotKind.PluginBot);
    }
}
