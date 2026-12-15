using DotArena.Engine.Rules;
using DotArena.Engine.Simulation;
using DotArena.Tests.Engine.TestSupport;

namespace DotArena.Tests.Engine.Simulation;

public sealed class RespawnAndGrowthTests
{
    [Fact]
    public async Task Killed_dot_respawns_after_the_respawn_delay_with_fresh_state()
    {
        var perks = new FakePerkRules()
            .Add("fast", stats: new StatDelta(50, 0, 0, 0))
            .Add("slow", stats: new StatDelta(-20, 0, 0, 0));
        // A cooldown longer than the respawn delay proves respawn clears it rather than letting it expire.
        var config = ArenaHarness.Quiet with { CooldownMs = 20_000 };
        var h = await ArenaHarness.CreateAsync(config, perks, ("a", 500, 500, 1_000), ("v", 550, 500, 100), ("w", 450, 500, 10_000));
        await h.StepAsync(new LoadoutCommand("v", ["fast"]));
        Assert.Equal(240, h.Dot("v").Speed);
        await h.StepAsync(h.Attack("v", "w")); // v fails and starts a long cooldown
        Assert.True(h.Dot("v").CoolingDown);

        var kill = await h.StepAsync(h.Attack("a", "v"));
        var deferred = await h.StepAsync(new LoadoutCommand("v", ["slow"]));
        var delay = config.Ticks(config.RespawnDelayMs);

        Assert.True(ArenaHarness.SingleCombat(kill).DefenderKilled);
        Assert.True(Assert.Single(deferred.Events.OfType<LoadoutChanged>()).Deferred);
        var dead = h.Dot("v");
        Assert.False(dead.Alive);
        Assert.Equal(0, dead.Power);
        Assert.Equal(160, dead.Speed); // modifiers are reset on death
        Assert.Equal(delay - 1, dead.RespawnRemainingTicks);

        var events = await h.StepUntilAsync(kill.Tick + delay - 1);
        Assert.Empty(events.OfType<DotSpawned>());
        Assert.False(h.Dot("v").Alive);
        Assert.Equal(1, h.Dot("v").RespawnRemainingTicks);

        var respawn = await h.StepAsync();
        var spawned = Assert.Single(respawn.Events.OfType<DotSpawned>());
        var back = h.Dot("v");
        Assert.Equal("v", spawned.DotId);
        Assert.Equal(kill.Tick + delay, respawn.Tick);
        Assert.True(back.Alive);
        Assert.InRange(back.Power, config.StartPowerMin, config.StartPowerMax);
        Assert.False(back.CoolingDown);
        Assert.Equal(0, back.CooldownRemainingTicks);
        Assert.False(back.RecentlyFought);
        Assert.True(back.JustSpawned);
        Assert.Equal(["slow"], back.Loadout);
        Assert.Null(back.PendingLoadout);
        Assert.Equal(128, back.Speed);
    }

    [Fact]
    public async Task Passive_growth_adds_growth_per_second_for_every_tick_rate_ticks()
    {
        var config = ArenaHarness.Quiet with { GrowthPerSecond = 2 };
        var h = await ArenaHarness.CreateAsync(config, ("a", 500, 500, 100));
        await h.StepAsync();
        var start = h.Dot("a").Power;
        Assert.Equal(2_000, h.Dot("a").GrowthMilliPerSecond);

        await h.StepUntilAsync(h.Tick + (config.TickRate / 2));
        Assert.Equal(start + 1, h.Dot("a").Power);

        await h.StepUntilAsync(h.Tick + (config.TickRate / 2));
        Assert.Equal(start + 2, h.Dot("a").Power);

        await h.StepUntilAsync(h.Tick + (config.TickRate * 10));
        Assert.Equal(start + 22, h.Dot("a").Power);
    }

    [Fact]
    public async Task Growth_never_exceeds_max_power()
    {
        var config = ArenaHarness.Quiet with { GrowthPerSecond = 2, MaxPower = 1_000 };
        var h = await ArenaHarness.CreateAsync(config, ("a", 500, 500, 999));

        await h.StepUntilAsync(h.Tick + (config.TickRate * 5));

        Assert.Equal(1_000, h.Dot("a").Power);
    }

    [Fact]
    public async Task Dead_dots_do_not_grow()
    {
        var config = ArenaHarness.Quiet with { GrowthPerSecond = 2 };
        var h = await ArenaHarness.CreateAsync(config, ("a", 500, 500, 1_000), ("v", 550, 500, 10));
        await h.StepAsync(h.Attack("a", "v"));

        await h.StepUntilAsync(h.Tick + (config.TickRate * 3));

        Assert.False(h.Dot("v").Alive);
        Assert.Equal(0, h.Dot("v").Power);
    }
}
