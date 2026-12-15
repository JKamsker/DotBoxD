using DotArena.Engine.Rules;
using DotArena.Engine.Simulation;
using DotArena.Tests.Engine.TestSupport;

namespace DotArena.Tests.Engine.Perks;

// A slow or hostile perk plugin must not stall the tick. When the host reports its per-tick perk budget as spent,
// the engine keeps current stat modifiers, refreshes them on a later tick, and resolves fights with base rates.
public sealed class PerkBudgetTests
{
    [Fact]
    public async Task Stat_refresh_waits_while_the_budget_is_spent_and_applies_once_it_is_back()
    {
        var perks = new FakePerkRules().Add("fast", stats: new StatDelta(50, 0, 0, 0));
        var h = await ArenaHarness.CreateAsync(ArenaHarness.Quiet, perks, ("a", 500, 500, 100));
        perks.OutOfBudget = true;

        await h.StepAsync(new LoadoutCommand("a", ["fast"]));
        await h.StepAsync();

        Assert.Equal(["fast"], h.Dot("a").Loadout);
        Assert.Equal(160, h.Dot("a").Speed);

        perks.OutOfBudget = false;
        await h.StepAsync();

        Assert.Equal(240, h.Dot("a").Speed);
    }

    [Fact]
    public async Task Fights_use_base_rates_without_asking_perks_while_the_budget_is_spent()
    {
        var perks = new FakePerkRules().Add("brute", asAttacker: new CombatDelta(0, 0, 50));
        var h = await ArenaHarness.CreateAsync(ArenaHarness.Quiet, perks, ("a", 500, 500, 1_000), ("d", 550, 500, 100));
        await h.StepAsync(new LoadoutCommand("a", ["brute"]));
        perks.OutOfBudget = true;

        var fight = await h.StepAsync(h.Attack("a", "d"));

        Assert.True(ArenaHarness.SingleCombat(fight).DefenderKilled);
        Assert.Empty(perks.CombatQueries);
        Assert.Equal(1_025, h.Dot("a").Power);
    }
}
