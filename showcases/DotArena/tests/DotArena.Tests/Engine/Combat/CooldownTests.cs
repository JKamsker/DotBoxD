using DotArena.Engine.Simulation;
using DotArena.Tests.Engine.TestSupport;

namespace DotArena.Tests.Engine.Combat;

public sealed class CooldownTests
{
    [Fact]
    public async Task Failed_attack_starts_cooldown_that_ends_exactly_after_cooldown_ticks()
    {
        var h = await ArenaHarness.CreateAsync(("a", 500, 500, 100), ("b", 550, 500, 10_000));
        var cooldown = h.Config.Ticks(h.Config.CooldownMs);

        var first = await h.StepAsync(h.Attack("a", "b"));
        var t = first.Tick;
        Assert.False(ArenaHarness.SingleCombat(first).AttackerWon);
        Assert.Equal(50, h.Dot("a").Power);
        Assert.Equal(9_980, h.Dot("b").Power);
        Assert.True(h.Dot("a").CoolingDown);
        Assert.Equal(cooldown, h.Dot("a").CooldownRemainingTicks);
        Assert.Equal(cooldown, h.Dot("a").CooldownTotalTicks);

        await h.StepUntilAsync(t + cooldown - 2);
        var early = await h.StepAsync(h.Attack("a", "b"));
        Assert.Equal(t + cooldown - 1, early.Tick);
        Assert.Equal(AttackRejection.CoolingDown, ArenaHarness.SingleRejection(early).Reason);
        Assert.Equal(50, h.Dot("a").Power);
        Assert.Equal(9_980, h.Dot("b").Power);

        var onTime = await h.StepAsync(h.Attack("a", "b"));
        Assert.Equal(t + cooldown, onTime.Tick);
        Assert.Single(onTime.Events.OfType<CombatResolved>());
        Assert.Equal(25, h.Dot("a").Power);
    }

    [Fact]
    public async Task Winning_attack_starts_cooldown()
    {
        var h = await ArenaHarness.CreateAsync(("a", 500, 500, 1_000), ("b", 550, 500, 10), ("c", 450, 500, 10));
        var cooldown = h.Config.Ticks(h.Config.CooldownMs);

        var kill = await h.StepAsync(h.Attack("a", "b"));
        await h.StepUntilAsync(kill.Tick + cooldown - 2);
        var early = await h.StepAsync(h.Attack("a", "c"));
        var onTime = await h.StepAsync(h.Attack("a", "c"));

        Assert.Equal(kill.Tick + cooldown - 1, early.Tick);
        Assert.Equal(AttackRejection.CoolingDown, ArenaHarness.SingleRejection(early).Reason);
        Assert.True(ArenaHarness.SingleCombat(onTime).DefenderKilled);
    }

    [Fact]
    public async Task Rejected_attack_does_not_start_cooldown_or_change_power()
    {
        var h = await ArenaHarness.CreateAsync(("a", 500, 500, 100), ("b", 550, 500, 50), ("c", 900, 500, 50));

        var rejected = await h.StepAsync(h.Attack("a", "c"));
        Assert.Equal(AttackRejection.OutOfRange, ArenaHarness.SingleRejection(rejected).Reason);
        h.AssertUntouched("a", 100);
        h.AssertUntouched("c", 50);

        var next = await h.StepAsync(h.Attack("a", "b"));

        Assert.Equal(rejected.Tick + 1, next.Tick);
        Assert.True(ArenaHarness.SingleCombat(next).DefenderKilled);
        Assert.Equal(112, h.Dot("a").Power);
    }
}
