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

    // The budget is per provider: one plugin's slow hooks must not switch off another plugin's perks.
    [Fact]
    public async Task A_spent_provider_loses_only_its_own_perks()
    {
        var perks = new FakePerkRules()
            .Add("slow", stats: new StatDelta(50, 0, 0, 0), asAttacker: new CombatDelta(0, 0, 50))
            .Add("brute", asAttacker: new CombatDelta(0, 0, 50));
        var h = await ArenaHarness.CreateAsync(
            ArenaHarness.Quiet, perks, ("a", 500, 500, 1_000), ("d", 550, 500, 100), ("other", 900, 900, 100));
        perks.OutOfBudgetPerks.Add("slow");

        await h.StepAsync(new LoadoutCommand("a", ["brute", "slow"]), new LoadoutCommand("other", ["brute"]));
        var fight = await h.StepAsync(h.Attack("a", "d"));

        // The dot holding the spent provider's perk keeps its old stats; the fight still gets the other provider's perk.
        Assert.Equal(160, h.Dot("a").Speed);
        Assert.True(ArenaHarness.SingleCombat(fight).DefenderKilled);
        Assert.Equal(["brute"], perks.CombatQueries.Select(q => q.PerkId));
        Assert.Equal(1_050, h.Dot("a").Power); // base 25% plus the perk, clamped to the configured 50%
    }

    // Re-sending the loadout a dot already has used to mark its stats dirty, buying an evaluation of every perk in it
    // on every tick for the price of one small message.
    [Fact]
    public async Task Resending_the_same_loadout_does_not_buy_another_evaluation()
    {
        var perks = new FakePerkRules().Add("fast", stats: new StatDelta(50, 0, 0, 0));
        var h = await ArenaHarness.CreateAsync(ArenaHarness.Quiet, perks, ("a", 500, 500, 100));
        await h.StepAsync(new LoadoutCommand("a", ["fast"]));
        await h.StepAsync();
        var before = perks.StatEvaluations;

        for (var i = 0; i < 3; i++)
        {
            await h.StepAsync(new LoadoutCommand("a", ["fast"]));
        }

        Assert.InRange(perks.StatEvaluations - before, 0, 1);
        Assert.Equal(240, h.Dot("a").Speed);
    }

    // The provider's share can run out in the middle of an evaluation, which then answers "no effect" for what it
    // skipped. That result must not replace the dot's modifiers.
    [Fact]
    public async Task An_evaluation_the_budget_cut_short_keeps_the_old_modifiers_and_is_retried()
    {
        var perks = new FakePerkRules().Add("fast", stats: new StatDelta(50, 0, 0, 0));
        var h = await ArenaHarness.CreateAsync(ArenaHarness.Quiet, perks, ("a", 500, 500, 100));
        await h.StepAsync(new LoadoutCommand("a", ["fast"]));
        Assert.Equal(240, h.Dot("a").Speed);

        perks.Add("fast", stats: new StatDelta(0, 0, 0, 0));
        perks.ExhaustedBy.Add("fast");
        h.Mutate("a", dot => dot.StatsDirty = true);
        await h.StepAsync();

        Assert.Equal(240, h.Dot("a").Speed);

        perks.ExhaustedBy.Clear();
        perks.OutOfBudgetPerks.Clear();
        perks.Add("fast", stats: new StatDelta(20, 0, 0, 0));
        await h.StepAsync();

        Assert.Equal(192, h.Dot("a").Speed);
    }

    [Fact]
    public async Task Resending_the_same_perks_in_another_order_does_not_buy_another_evaluation()
    {
        var perks = new FakePerkRules().Add("a").Add("b");
        var h = await ArenaHarness.CreateAsync(ArenaHarness.Quiet, perks, ("p", 500, 500, 100));
        await h.StepAsync(new LoadoutCommand("p", ["a", "b"]));
        await h.StepAsync();
        var before = perks.StatEvaluations;

        await h.StepAsync(new LoadoutCommand("p", ["b", "a"]));
        await h.StepAsync(new LoadoutCommand("p", ["a", "b"]));

        Assert.InRange(perks.StatEvaluations - before, 0, 2);
    }
}
