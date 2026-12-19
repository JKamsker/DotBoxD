using DotArena.Engine.Simulation;
using DotArena.Tests.Engine.TestSupport;

namespace DotArena.Tests.Engine.Combat;

public sealed class AttackValidationTests
{
    [Theory]
    [InlineData(610, 500)] // straight line, distance exactly 110
    [InlineData(566, 588)] // 66-88-110 triangle, distance exactly 110
    public async Task Attack_at_exactly_attack_range_is_accepted(int targetX, int targetY)
    {
        var h = await ArenaHarness.CreateAsync(("a", 500, 500, 100), ("b", targetX, targetY, 50));

        var result = await h.StepAsync(h.Attack("a", "b"));

        Assert.Empty(result.Events.OfType<AttackRejected>());
        Assert.True(ArenaHarness.SingleCombat(result).DefenderKilled);
    }

    [Theory]
    [InlineData(611, 500)]
    [InlineData(567, 588)]
    public async Task Attack_one_unit_beyond_range_is_rejected(int targetX, int targetY)
    {
        var h = await ArenaHarness.CreateAsync(("a", 500, 500, 100), ("b", targetX, targetY, 50));

        var result = await h.StepAsync(h.Attack("a", "b"));

        Assert.Equal(AttackRejection.OutOfRange, ArenaHarness.SingleRejection(result).Reason);
        h.AssertUntouched("a", 100);
        h.AssertUntouched("b", 50);
    }

    [Fact]
    public async Task Self_target_is_rejected()
    {
        var h = await ArenaHarness.CreateAsync(("a", 500, 500, 100));

        var result = await h.StepAsync(h.Attack("a", "a"));

        Assert.Equal(AttackRejection.SelfTarget, ArenaHarness.SingleRejection(result).Reason);
        h.AssertUntouched("a", 100);
    }

    [Fact]
    public async Task Unknown_target_and_unknown_actor_are_rejected()
    {
        var h = await ArenaHarness.CreateAsync(("a", 500, 500, 100));

        var result = await h.StepAsync(h.Attack("a", "ghost"), new AttackCommand("ghost", "a", 1));

        var reasons = result.Events.OfType<AttackRejected>().Select(r => r.Reason);
        Assert.Equal([AttackRejection.UnknownTarget, AttackRejection.UnknownActor], reasons);
        h.AssertUntouched("a", 100);
    }

    [Fact]
    public async Task Dead_target_and_dead_actor_are_rejected()
    {
        var h = await ArenaHarness.CreateAsync(("a", 500, 500, 100), ("b", 550, 500, 50), ("c", 520, 500, 500));
        await h.StepAsync(h.Attack("a", "b"));
        Assert.False(h.Dot("b").Alive);

        var result = await h.StepAsync(h.Attack("c", "b"), h.Attack("b", "a"));

        var reasons = result.Events.OfType<AttackRejected>().Select(r => r.Reason);
        Assert.Equal([AttackRejection.TargetDead, AttackRejection.ActorDead], reasons);
        Assert.Empty(result.Events.OfType<CombatResolved>());
        h.AssertUntouched("c", 500);
    }

    [Fact]
    public async Task Repeated_or_stale_sequence_is_rejected_even_when_otherwise_valid()
    {
        var h = await ArenaHarness.CreateAsync(("a", 500, 500, 100), ("b", 550, 500, 10_000));
        var accepted = await h.StepAsync(new AttackCommand("a", "b", 5));
        Assert.Single(accepted.Events.OfType<CombatResolved>());
        await h.StepUntilAsync(h.Tick + h.Config.Ticks(h.Config.CooldownMs));
        var powerA = h.Dot("a").Power;
        var powerB = h.Dot("b").Power;

        var same = await h.StepAsync(new AttackCommand("a", "b", 5));
        var stale = await h.StepAsync(new AttackCommand("a", "b", 4));

        Assert.Equal(AttackRejection.Duplicate, ArenaHarness.SingleRejection(same).Reason);
        Assert.Equal(AttackRejection.Duplicate, ArenaHarness.SingleRejection(stale).Reason);
        Assert.Equal(powerA, h.Dot("a").Power);
        Assert.Equal(powerB, h.Dot("b").Power);
        Assert.False(h.Dot("a").CoolingDown);

        var next = await h.StepAsync(new AttackCommand("a", "b", 6));
        Assert.Single(next.Events.OfType<CombatResolved>());
    }

    [Fact]
    public async Task Duplicate_is_detected_before_cooldown()
    {
        var h = await ArenaHarness.CreateAsync(("a", 500, 500, 100), ("b", 550, 500, 10_000));
        await h.StepAsync(new AttackCommand("a", "b", 3));

        var replay = await h.StepAsync(new AttackCommand("a", "b", 3));

        Assert.Equal(AttackRejection.Duplicate, ArenaHarness.SingleRejection(replay).Reason);
    }

    [Fact]
    public async Task Duplicate_within_one_tick_is_rejected()
    {
        var h = await ArenaHarness.CreateAsync(("a", 500, 500, 100), ("b", 550, 500, 50), ("c", 450, 500, 50));

        var result = await h.StepAsync(new AttackCommand("a", "b", 7), new AttackCommand("a", "c", 7));

        Assert.Equal("b", ArenaHarness.SingleCombat(result).DefenderId);
        Assert.Equal(AttackRejection.Duplicate, ArenaHarness.SingleRejection(result).Reason);
        Assert.True(h.Dot("c").Alive);
    }

    [Fact]
    public async Task A_rejected_request_still_consumes_its_sequence()
    {
        var h = await ArenaHarness.CreateAsync(("a", 500, 500, 100), ("b", 900, 500, 50));
        var far = await h.StepAsync(new AttackCommand("a", "b", 1));
        Assert.Equal(AttackRejection.OutOfRange, ArenaHarness.SingleRejection(far).Reason);
        h.Place("b", 550, 500, 50);

        var replay = await h.StepAsync(new AttackCommand("a", "b", 1));

        Assert.Equal(AttackRejection.Duplicate, ArenaHarness.SingleRejection(replay).Reason);
        Assert.True(h.Dot("b").Alive);
    }
}
