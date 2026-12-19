using DotArena.Engine.Rules;
using DotArena.Engine.Simulation;
using DotArena.Tests.Engine.TestSupport;

namespace DotArena.Tests.Engine.Perks;

public sealed class LoadoutTests
{
    [Fact]
    public async Task Loadout_drops_unavailable_and_blank_ids_deduplicates_and_caps_at_max_perks()
    {
        var perks = new FakePerkRules().Add("a").Add("b").Add("c").Add("revoked");
        perks.Revoked.Add("revoked");
        var h = await ArenaHarness.CreateAsync(ArenaHarness.Quiet, perks, ("p", 500, 500, 100));

        var result = await h.StepAsync(new LoadoutCommand("p", ["missing", "", " ", "revoked", "a", "a", "b", "c"]));

        var changed = Assert.Single(result.Events.OfType<LoadoutChanged>());
        Assert.False(changed.Deferred);
        Assert.Equal(["a", "b"], changed.Active);
        Assert.Equal(["a", "b"], h.Dot("p").Loadout);
        Assert.Null(h.Dot("p").PendingLoadout);
    }

    [Fact]
    public async Task Max_perks_per_dot_is_configurable()
    {
        var perks = new FakePerkRules().Add("a").Add("b").Add("c");
        var h = await ArenaHarness.CreateAsync(ArenaHarness.Quiet with { MaxPerksPerDot = 1 }, perks, ("p", 500, 500, 100));

        await h.StepAsync(new LoadoutCommand("p", ["c", "a"]));

        Assert.Equal(["c"], h.Dot("p").Loadout);
    }

    [Fact]
    public async Task Loadout_during_combat_lock_is_deferred_for_both_combatants()
    {
        var perks = new FakePerkRules().Add("fast", stats: new StatDelta(50, 0, 0, 0));
        var h = await ArenaHarness.CreateAsync(ArenaHarness.Quiet, perks, ("a", 500, 500, 100), ("d", 550, 500, 10_000));
        var fight = await h.StepAsync(h.Attack("a", "d"));
        var lockTicks = h.Config.Ticks(h.Config.LoadoutCombatLockMs);

        await h.StepUntilAsync(fight.Tick + lockTicks - 2);
        var locked = await h.StepAsync(new LoadoutCommand("a", ["fast"]), new LoadoutCommand("d", ["fast"]));

        Assert.Equal(fight.Tick + lockTicks - 1, locked.Tick);
        Assert.All(locked.Events.OfType<LoadoutChanged>(), e => Assert.True(e.Deferred));
        Assert.Equal(2, locked.Events.OfType<LoadoutChanged>().Count());
        Assert.Empty(h.Dot("a").Loadout);
        Assert.Equal(["fast"], h.Dot("a").PendingLoadout);
        Assert.Equal(160, h.Dot("a").Speed);
        Assert.Equal(["fast"], h.Dot("d").PendingLoadout);
    }

    [Fact]
    public async Task Loadout_is_applied_immediately_once_the_combat_lock_has_passed()
    {
        var perks = new FakePerkRules().Add("fast", stats: new StatDelta(50, 0, 0, 0));
        var h = await ArenaHarness.CreateAsync(ArenaHarness.Quiet, perks, ("a", 500, 500, 100), ("d", 550, 500, 10_000));
        var fight = await h.StepAsync(h.Attack("a", "d"));
        await h.StepUntilAsync(fight.Tick + h.Config.Ticks(h.Config.LoadoutCombatLockMs) - 1);

        var free = await h.StepAsync(new LoadoutCommand("a", ["fast"]));

        Assert.False(Assert.Single(free.Events.OfType<LoadoutChanged>()).Deferred);
        Assert.Equal(["fast"], h.Dot("a").Loadout);
        Assert.Equal(240, h.Dot("a").Speed);
    }

    [Fact]
    public async Task Deferred_loadout_applies_on_its_own_when_the_combat_lock_passes()
    {
        var perks = new FakePerkRules().Add("fast", stats: new StatDelta(50, 0, 0, 0));
        var h = await ArenaHarness.CreateAsync(ArenaHarness.Quiet, perks, ("a", 500, 500, 100), ("d", 550, 500, 10_000));
        var fight = await h.StepAsync(h.Attack("a", "d"));
        var lockTicks = h.Config.Ticks(h.Config.LoadoutCombatLockMs);
        await h.StepAsync(new LoadoutCommand("a", ["fast"]));

        await h.StepUntilAsync(fight.Tick + lockTicks - 1);
        Assert.Equal(["fast"], h.Dot("a").PendingLoadout);

        var released = await h.StepAsync();

        var applied = Assert.Single(released.Events.OfType<LoadoutChanged>());
        Assert.False(applied.Deferred);
        Assert.Equal(["fast"], h.Dot("a").Loadout);
        Assert.Null(h.Dot("a").PendingLoadout);
        Assert.Equal(240, h.Dot("a").Speed);
    }

    [Fact]
    public async Task Loadout_deferred_by_combat_is_applied_at_respawn()
    {
        var perks = new FakePerkRules()
            .Add("old", stats: new StatDelta(50, 0, 0, 0))
            .Add("new", stats: new StatDelta(-50, 0, 0, 0));
        var h = await ArenaHarness.CreateAsync(ArenaHarness.Quiet, perks, ("a", 500, 500, 100), ("d", 550, 500, 10_000));
        await h.StepAsync(new LoadoutCommand("a", ["old"]));
        await h.StepAsync(h.Attack("a", "d")); // a survives (fails) and is now combat-locked
        await h.StepAsync(new LoadoutCommand("a", ["new"]));
        Assert.Equal(["old"], h.Dot("a").Loadout);
        Assert.Equal(240, h.Dot("a").Speed);

        h.Place("d", 550, 500, 10_000);
        await h.StepUntilAsync(h.Tick + h.Config.Ticks(h.Config.CooldownMs));
        var kill = await h.StepAsync(h.Attack("d", "a"));
        Assert.True(ArenaHarness.SingleCombat(kill).DefenderKilled);
        await h.StepUntilAsync(kill.Tick + h.Config.Ticks(h.Config.RespawnDelayMs));

        var back = h.Dot("a");
        Assert.True(back.Alive);
        Assert.Equal(["new"], back.Loadout);
        Assert.Null(back.PendingLoadout);
        Assert.Equal(80, back.Speed);
    }
}
