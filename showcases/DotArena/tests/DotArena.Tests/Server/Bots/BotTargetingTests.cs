using DotArena.Contracts;
using DotArena.Plugins.Bots.Sensing;

namespace DotArena.Tests.Server.Bots;

/// <summary>
/// The worker-side selection rule. The pushdown kernel implements the same rule as IR; the smoke run
/// (<c>--smoke</c>) checks all three execution modes produce identical checksums on a frozen world.
/// </summary>
public sealed class BotTargetingTests
{
    private static readonly BotSelf Self = new("bot", 0, 0, 150, Alive: true, CooldownReady: true, AttackRange: 110);

    [Fact]
    public void Prefers_recently_fought_then_fresh_then_nearest()
    {
        DotPublicState[] nearby =
        [
            new("close", 10, 0, true, false, false, false),
            new("fresh", 50, 0, true, false, false, true),
            new("fought", 90, 0, true, false, true, false)
        ];

        var selection = BotTargeting.Select(Self, nearby);

        Assert.Equal("fought", selection.TargetId);
        Assert.Equal(0, selection.TargetPriority);
        Assert.Equal("close", selection.NearestId);
        Assert.Equal(100, selection.NearestDistSq);
        Assert.Equal(3, selection.NearbyCount);
    }

    [Fact]
    public void Ignores_dead_dots_and_breaks_ties_by_distance()
    {
        DotPublicState[] nearby =
        [
            new("dead", 1, 0, false, false, true, false),
            new("b", 30, 0, true, false, false, false),
            new("a", 20, 0, true, false, false, false)
        ];

        var selection = BotTargeting.Select(Self, nearby);

        Assert.Equal("a", selection.TargetId);
        Assert.Equal(2, selection.NearbyCount);
    }

    [Fact]
    public void Checksum_detects_any_difference()
    {
        var one = BotTargeting.Select(Self, [new("a", 20, 0, true, false, false, false)]);
        var two = one with { TargetX = 21 };

        Assert.Equal(BotTargeting.Checksum([one]), BotTargeting.Checksum([one]));
        Assert.NotEqual(BotTargeting.Checksum([one]), BotTargeting.Checksum([two]));
    }
}
