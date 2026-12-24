using DotArena.Engine.Rules;
using DotArena.Engine.Simulation;
using DotArena.Tests.Engine.TestSupport;

namespace DotArena.Tests.Engine.Perks;

public sealed class PerkCompositionTests
{
    [Fact]
    public async Task Stat_deltas_are_summed_and_only_the_composed_value_is_clamped()
    {
        var perks = new FakePerkRules()
            .Add("p1", stats: new StatDelta(80, 150, -40, 20))
            .Add("p2", stats: new StatDelta(80, 150, -40, 20))
            .Add("s1", stats: new StatDelta(30, -10, 10, 5))
            .Add("s2", stats: new StatDelta(20, -20, 15, 5));
        var config = ArenaHarness.Quiet with { GrowthPerSecond = 2 };
        var h = await ArenaHarness.CreateAsync(config, perks, ("clamped", 500, 500, 100), ("summed", 900, 900, 100));

        var result = await h.StepAsync(new LoadoutCommand("clamped", ["p1", "p2"]), new LoadoutCommand("summed", ["s1", "s2"]));

        Assert.Equal(2, result.Events.OfType<LoadoutChanged>().Count(e => !e.Deferred));
        var clamped = h.Dot("clamped");
        Assert.Equal(320, clamped.Speed); // +160 clamped to SpeedBounds.Max (+100)
        Assert.Equal(6_000, clamped.GrowthMilliPerSecond); // +300 clamped to +200
        Assert.Equal(config.Ticks(1_500), clamped.CooldownTotalTicks); // -80 clamped to -50
        Assert.Equal(143, clamped.AttackRange); // +40 clamped to +30
        var summed = h.Dot("summed");
        Assert.Equal(240, summed.Speed); // +50
        Assert.Equal(1_400, summed.GrowthMilliPerSecond); // -30
        Assert.Equal(config.Ticks(3_750), summed.CooldownTotalTicks); // +25
        Assert.Equal(121, summed.AttackRange); // +10
    }

    [Fact]
    public async Task Composed_cooldown_never_drops_below_min_cooldown()
    {
        var perks = new FakePerkRules().Add("haste", stats: new StatDelta(0, 0, -50, 0));
        var config = ArenaHarness.Quiet with { MinCooldownMs = 2_000 };
        var h = await ArenaHarness.CreateAsync(config, perks, ("a", 500, 500, 100));

        await h.StepAsync(new LoadoutCommand("a", ["haste"]));

        Assert.Equal(config.Ticks(2_000), h.Dot("a").CooldownTotalTicks);
    }

    [Fact]
    public async Task Attacker_and_defender_combat_deltas_are_summed_then_clamped()
    {
        var h = await CreateDuelAsync(attackerPower: 100, defenderPower: 200);

        var result = await h.StepAsync(h.Attack("a", "d"));

        Assert.False(ArenaHarness.SingleCombat(result).AttackerWon);
        Assert.Equal(10, h.Dot("a").Power); // penalty 50 + 20 + 20 + 20 = 110, clamped to 90
        Assert.Equal(150, h.Dot("d").Power); // damage 20 + 40 + 40 = 100, clamped to 50
        Assert.Equal(
            ["brute1:A:lost", "brute2:A:lost", "shell:D:lost"],
            Queries(h));
    }

    [Fact]
    public async Task Kill_reward_deltas_are_summed_then_clamped()
    {
        var h = await CreateDuelAsync(attackerPower: 200, defenderPower: 100);

        var result = await h.StepAsync(h.Attack("a", "d"));

        Assert.True(ArenaHarness.SingleCombat(result).DefenderKilled);
        Assert.Equal(250, h.Dot("a").Power); // reward 25 + 40 + 40 = 105, clamped to 50
        Assert.Equal(["brute1:A:won", "brute2:A:won", "shell:D:won"], Queries(h));
    }

    [Fact]
    public async Task Combat_deltas_within_bounds_are_not_clamped()
    {
        var perks = new FakePerkRules()
            .Add("edge", asAttacker: new CombatDelta(10, -5, 0))
            .Add("guard", asDefender: new CombatDelta(10, -5, 0));
        var h = await ArenaHarness.CreateAsync(ArenaHarness.Quiet, perks, ("a", 500, 500, 100), ("d", 550, 500, 200));
        await h.StepAsync(new LoadoutCommand("a", ["edge"]), new LoadoutCommand("d", ["guard"]));

        await h.StepAsync(h.Attack("a", "d"));

        Assert.Equal(30, h.Dot("a").Power); // penalty 70
        Assert.Equal(190, h.Dot("d").Power); // damage 10
    }

    [Fact]
    public async Task Revoked_perk_contributes_nothing_to_stats_or_combat()
    {
        var perks = new FakePerkRules()
            .Add("fast", stats: new StatDelta(50, 0, 0, 0), asAttacker: new CombatDelta(40, 0, 0));
        var h = await ArenaHarness.CreateAsync(ArenaHarness.Quiet, perks, ("a", 500, 500, 80), ("d", 550, 500, 100));
        await h.StepAsync(new LoadoutCommand("a", ["fast"]));
        Assert.Equal(240, h.Dot("a").Speed);

        perks.Revoked.Add("fast");
        await h.StepUntilAsync(h.Tick + h.Config.Ticks(h.Config.StatRefreshMs));
        var result = await h.StepAsync(h.Attack("a", "d"));

        Assert.Equal(160, h.Dot("a").Speed);
        Assert.Equal(["fast"], h.Dot("a").Loadout);
        Assert.Empty(perks.CombatQueries);
        Assert.Single(result.Events.OfType<CombatResolved>());
        Assert.Equal((40, 84), (h.Dot("a").Power, h.Dot("d").Power));
    }

    [Fact]
    public async Task Throwing_stat_perk_yields_zero_and_a_fault_while_the_tick_completes()
    {
        var perks = new FakePerkRules()
            .Add("boom", stats: new StatDelta(90, 0, 0, 0), throws: true)
            .Add("fast", stats: new StatDelta(50, 0, 0, 0));
        var h = await ArenaHarness.CreateAsync(ArenaHarness.Quiet, perks, ("a", 500, 500, 100));

        var result = await h.StepAsync(new LoadoutCommand("a", ["boom", "fast"]));

        var fault = Assert.Single(result.Events.OfType<PerkFault>());
        Assert.Equal(("boom", "stat fault in boom"), (fault.PerkId, fault.Message));
        Assert.Equal(result.Tick, h.World.Snapshot.Tick);
        Assert.Equal(240, h.Dot("a").Speed);
    }

    [Fact]
    public async Task Throwing_combat_perk_yields_zero_and_a_fault_while_combat_resolves()
    {
        var perks = new FakePerkRules()
            .Add("boom", asAttacker: new CombatDelta(40, 30, 0), throws: true);
        var h = await ArenaHarness.CreateAsync(ArenaHarness.Quiet, perks, ("a", 500, 500, 80), ("d", 550, 500, 100));
        await h.StepAsync(new LoadoutCommand("a", ["boom"])); // also faults the stat refresh

        var result = await h.StepAsync(h.Attack("a", "d"));

        Assert.Equal("boom", Assert.Single(result.Events.OfType<PerkFault>()).PerkId);
        Assert.Single(result.Events.OfType<CombatResolved>());
        Assert.Equal((40, 84), (h.Dot("a").Power, h.Dot("d").Power));
    }

    private static async Task<ArenaHarness> CreateDuelAsync(int attackerPower, int defenderPower)
    {
        var perks = new FakePerkRules()
            .Add("brute1", asAttacker: new CombatDelta(20, 40, 40))
            .Add("brute2", asAttacker: new CombatDelta(20, 40, 40))
            // Its attacker-side delta must be ignored: the defender's perks are asked with IsAttacker = false.
            .Add("shell", asAttacker: new CombatDelta(-90, -90, -90), asDefender: new CombatDelta(20, 0, 0));
        var h = await ArenaHarness.CreateAsync(
            ArenaHarness.Quiet,
            perks,
            ("a", 500, 500, attackerPower),
            ("d", 550, 500, defenderPower));
        await h.StepAsync(new LoadoutCommand("a", ["brute2", "brute1"]), new LoadoutCommand("d", ["shell"]));
        return h;
    }

    private static List<string> Queries(ArenaHarness h)
        => [.. ((FakePerkRules)h.Perks!).CombatQueries.Select(q => q.PerkId + (q.IsAttacker ? ":A:" : ":D:") + (q.AttackerWon ? "won" : "lost"))];
}
