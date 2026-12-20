using DotArena.Engine.Simulation;
using DotArena.Server;
using DotArena.Server.Game;
using DotArena.Server.Operator;
using DotArena.Server.Plugins.Lifecycle;
using DotArena.Tests.Engine.TestSupport;

namespace DotArena.Tests.Server.Operator;

// The operator sees rejected attacks split by who sent them and why, so a high rejection rate can be traced.
public sealed class RejectionCountsTests
{
    [Fact]
    public void Rows_are_split_by_actor_and_columns_list_only_reasons_that_occurred()
    {
        var counts = new RejectionCounts();
        counts.Record("bot: hunter", AttackRejection.TargetDead);
        counts.Record("bot: hunter", AttackRejection.TargetDead);
        counts.Record("bot: hunter", AttackRejection.OutOfRange);
        counts.Record("human", AttackRejection.CoolingDown);

        var table = counts.Snapshot();

        Assert.Equal(4, table.Total);
        Assert.Equal(["TargetDead", "OutOfRange", "CoolingDown"], table.Reasons);
        Assert.Collection(
            table.ByActor,
            hunter => AssertRow(hunter, "bot: hunter", 3, [2, 1, 0]),
            human => AssertRow(human, "human", 1, [0, 0, 1]));
    }

    [Fact]
    public void An_empty_table_has_no_columns_or_rows()
    {
        var table = new RejectionCounts().Snapshot();

        Assert.Equal(0, table.Total);
        Assert.Empty(table.Reasons);
        Assert.Empty(table.ByActor);
    }

    [Theory]
    [InlineData(DotKind.Human, null, "human")]
    [InlineData(DotKind.Drifter, null, "drifter")]
    [InlineData(DotKind.PluginBot, "coward", "bot: coward")]
    [InlineData(DotKind.PluginBot, null, "bot")]
    [InlineData(null, null, "unknown")]
    public void Actor_labels_are_coarse(DotKind? kind, string? behavior, string expected)
        => Assert.Equal(expected, RejectionCounts.ActorLabel(kind, behavior));

    [Fact]
    public async Task The_game_loop_records_each_rejection_with_its_actor_and_reason()
    {
        await using var runtime = new ArenaRuntime(
            ArenaHarness.Quiet with { Drifters = 1 },
            new DotArenaOptions { AutoStartPlugins = false, WorkerIsolation = WorkerIsolationMode.Off, Bots = new(StringComparer.Ordinal) });
        var human = runtime.Players.Join(runtime.Players.IssueToken(), "p", "10.0.0.1", out _)!;
        await runtime.Loop.StepAsync();
        var drifter = Assert.Single(runtime.World.Snapshot.Dots, d => d.Kind == DotKind.Drifter).Id;

        runtime.World.Enqueue(new AttackCommand(human.Id, "no-such-dot", 1));
        runtime.World.Enqueue(new AttackCommand(drifter, drifter, 1));
        runtime.World.Enqueue(new AttackCommand("ghost", human.Id, 1));
        await runtime.Loop.StepAsync();

        var rows = runtime.Metrics.Rejections.Snapshot().ByActor.ToDictionary(r => r.Actor, r => r.Total);
        Assert.Equal(1, rows["human"]);
        Assert.Equal(1, rows["unknown"]);
        Assert.True(rows["drifter"] >= 1);
        var reasons = runtime.Metrics.Rejections.Snapshot().Reasons;
        Assert.Contains("UnknownTarget", reasons);
        Assert.Contains("SelfTarget", reasons);
        Assert.Contains("UnknownActor", reasons);
    }

    private static void AssertRow(RejectionRow row, string actor, long total, long[] counts)
    {
        Assert.Equal(actor, row.Actor);
        Assert.Equal(total, row.Total);
        Assert.Equal(counts, row.Counts);
    }
}
