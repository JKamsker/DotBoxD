using DotArena.Engine;
using DotArena.Engine.Simulation;
using DotArena.Tests.Engine.TestSupport;

namespace DotArena.Tests.Engine.Combat;

public sealed class ConcurrentAttackTests
{
    [Fact]
    public async Task First_attacker_in_arrival_order_kills_and_second_is_rejected_without_effect()
    {
        var h = await ArenaHarness.CreateAsync(("a1", 500, 500, 150), ("a2", 600, 500, 160), ("t", 550, 500, 100));

        var result = await h.StepAsync(h.Attack("a1", "t"), h.Attack("a2", "t"));

        var combat = ArenaHarness.SingleCombat(result);
        Assert.Equal(("a1", "t", true), (combat.AttackerId, combat.DefenderId, combat.DefenderKilled));
        var rejected = ArenaHarness.SingleRejection(result);
        Assert.Equal(("a2", AttackRejection.TargetDead), (rejected.ActorId, rejected.Reason));
        Assert.Equal(175, h.Dot("a1").Power);
        Assert.False(h.Dot("t").Alive);
        h.AssertUntouched("a2", 160);

        // a2 has no cooldown, so it can attack again on the very next tick.
        var next = await h.StepAsync(h.Attack("a2", "a1"));
        Assert.Single(next.Events.OfType<CombatResolved>());
    }

    [Fact]
    public async Task Later_attacks_in_a_tick_see_the_results_of_earlier_ones()
    {
        var h = await ArenaHarness.CreateAsync(("a", 500, 500, 100), ("b", 550, 500, 90), ("c", 450, 500, 110));

        var result = await h.StepAsync(h.Attack("a", "b"), h.Attack("c", "a"));

        var combats = result.Events.OfType<CombatResolved>().ToList();
        Assert.Equal(2, combats.Count);
        Assert.True(combats[0].DefenderKilled);
        Assert.False(combats[1].AttackerWon); // c (110) now faces a at 122, not 100
        Assert.Equal(100, h.Dot("a").Power); // 122 - floor(0.2 * 110)
        Assert.Equal(55, h.Dot("c").Power);
    }

    [Fact]
    public async Task Defender_reduced_to_zero_power_stays_alive()
    {
        var config = ArenaHarness.Quiet with
        {
            DefenderDamagePercent = 100,
            DefenderDamageBounds = new PercentRange(0, 100),
        };
        var h = await ArenaHarness.CreateAsync(config, ("a", 500, 500, 50), ("b", 550, 500, 50));

        var result = await h.StepAsync(h.Attack("a", "b"));

        Assert.False(ArenaHarness.SingleCombat(result).DefenderKilled);
        Assert.True(h.Dot("b").Alive);
        Assert.Equal(0, h.Dot("b").Power);
        Assert.Equal(25, h.Dot("a").Power);
    }
}
