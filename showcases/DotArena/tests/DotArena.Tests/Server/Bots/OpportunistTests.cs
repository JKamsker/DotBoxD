using DotArena.Contracts;
using DotArena.Plugins.Bots.Behaviors;

namespace DotArena.Tests.Server.Bots;

/// <summary>
/// The Opportunist pounces on dots seen surviving a fight. A sighting is a past position, so it only strikes a
/// survivor this round's sensing confirms alive and in range, and never itself.
/// </summary>
public sealed class OpportunistTests
{
    private const int Range = 110;

    [Fact]
    public void Does_not_pounce_on_its_own_sighting()
    {
        var board = Board(new WeakenedSighting("bot", 0, 0));

        var intent = Decide(Selection(target: ("other", 50, 0)), board);

        Assert.NotEqual("bot", intent.AttackTargetId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Strikes_a_survivor_sensing_confirms_in_range(bool asTarget)
    {
        var board = Board(new WeakenedSighting("survivor", 300, 0));
        var selection = asTarget
            ? Selection(target: ("survivor", 60, 0), nearest: ("close", 20, 0))
            : Selection(target: ("other", 90, 0), nearest: ("survivor", 60, 0));

        var intent = Decide(selection, board);

        Assert.Equal("survivor", intent.AttackTargetId);
    }

    [Fact]
    public void Heads_for_an_unconfirmed_sighting_without_striking()
    {
        var board = Board(new WeakenedSighting("survivor", 50, 0));

        var intent = Decide(Selection(target: ("other", 0, 200), nearest: ("other", 0, 200)), board);

        Assert.Equal("", intent.AttackTargetId);
        Assert.True(intent.MoveX > 0);
    }

    [Fact]
    public void Does_not_strike_a_survivor_that_moved_out_of_range()
    {
        var board = Board(new WeakenedSighting("survivor", 50, 0));

        var intent = Decide(Selection(target: ("survivor", 400, 0)), board);

        Assert.Equal("", intent.AttackTargetId);
        Assert.True(intent.MoveX > 0);
    }

    private static SightingBoard Board(params WeakenedSighting[] sightings)
    {
        var board = new SightingBoard();
        foreach (var sighting in sightings)
        {
            board.Observe(sighting);
        }

        return board;
    }

    private static BotIntent Decide(BotSelection selection, SightingBoard board)
        => BotBrains.Decide(BotBrains.Opportunist, selection, selection.Power, board, new Random(1));

    private static BotSelection Selection((string Id, int X, int Y) target, (string Id, int X, int Y)? nearest = null)
    {
        var n = nearest ?? target;
        return new BotSelection(
            "bot", 0, 0, 150, CooldownReady: true, Range,
            target.Id, target.X, target.Y, (target.X * target.X) + (target.Y * target.Y), TargetPriority: 0,
            n.Id, n.X, n.Y, (n.X * n.X) + (n.Y * n.Y), NearbyCount: 2);
    }
}
