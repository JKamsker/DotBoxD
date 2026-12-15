using DotArena.Engine.Simulation;
using DotArena.Tests.Engine.TestSupport;

namespace DotArena.Tests.Engine.Simulation;

public sealed class CommandTests
{
    [Fact]
    public async Task Join_spawns_a_dot_with_start_power_and_ignores_duplicate_ids()
    {
        var h = new ArenaHarness();

        var result = await h.StepAsync(
            new JoinCommand("p1", "Alice", DotKind.Human, "conn-1"),
            new JoinCommand("p1", "Impostor", DotKind.Human, "conn-2"));

        Assert.Equal("p1", Assert.Single(result.Events.OfType<DotSpawned>()).DotId);
        var dot = Assert.Single(h.World.Snapshot.Dots);
        Assert.Equal(("Alice", DotKind.Human, "conn-1"), (dot.Name, dot.Kind, dot.ControllerId));
        Assert.True(dot.Alive);
        Assert.True(dot.JustSpawned);
        Assert.InRange(dot.Power, h.Config.StartPowerMin, h.Config.StartPowerMax);
        Assert.InRange(dot.X, 0, h.Config.Width);
        Assert.InRange(dot.Y, 0, h.Config.Height);
        Assert.Equal(h.Config.AttackRange, dot.AttackRange);
        Assert.Equal(h.Config.BaseSpeed, dot.Speed);
        Assert.Empty(dot.Loadout);
    }

    [Fact]
    public async Task Leave_removes_the_dot()
    {
        var h = await ArenaHarness.CreateAsync(("a", 500, 500, 100), ("b", 550, 500, 100));

        await h.StepAsync(new LeaveCommand("a"), new LeaveCommand("nobody"));

        Assert.False(h.World.Snapshot.TryGet("a", out _));
        Assert.Equal("b", Assert.Single(h.World.Snapshot.Dots).Id);
    }

    [Fact]
    public async Task Move_direction_is_normalized_and_applied_at_base_speed()
    {
        var h = await ArenaHarness.CreateAsync(("a", 1000, 1000, 100));

        await h.StepAsync(new MoveCommand("a", 3, 4)); // unit (0.6, 0.8), 160 / 20 = 8 units per tick
        Assert.Equal((1004, 1006), (h.Dot("a").X, h.Dot("a").Y));

        // A new intent replaces the old one and stays in effect until replaced.
        await h.StepAsync(new MoveCommand("a", 0, -2));
        await h.StepUntilAsync(h.Tick + 4);
        Assert.Equal((1004, 966), (h.Dot("a").X, h.Dot("a").Y));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(double.NaN, 1)]
    [InlineData(double.PositiveInfinity, 0)]
    public async Task Zero_or_invalid_direction_stops_the_dot(double dirX, double dirY)
    {
        var h = await ArenaHarness.CreateAsync(("a", 1000, 1000, 100));
        await h.StepAsync(new MoveCommand("a", 1, 0));
        Assert.Equal(1008, h.Dot("a").X);

        await h.StepAsync(new MoveCommand("a", dirX, dirY));
        await h.StepAsync();

        Assert.Equal((1008, 1000), (h.Dot("a").X, h.Dot("a").Y));
    }

    [Fact]
    public async Task Movement_is_clamped_to_the_arena()
    {
        var h = await ArenaHarness.CreateAsync(("a", 5, 2395, 100));

        await h.StepAsync(new MoveCommand("a", -1, 1));

        Assert.Equal((0, 2400), (h.Dot("a").X, h.Dot("a").Y));
    }

    [Fact]
    public async Task Commands_for_unknown_actors_are_ignored()
    {
        var h = new ArenaHarness();

        var result = await h.StepAsync(new MoveCommand("ghost", 1, 0), new LoadoutCommand("ghost", ["x"]));

        Assert.Empty(result.Events);
        Assert.Empty(h.World.Snapshot.Dots);
    }

    [Fact]
    public async Task Set_drifters_adds_and_removes_host_bots()
    {
        var h = new ArenaHarness();

        var grow = await h.StepAsync(new SetDriftersCommand(25));
        Assert.Equal(25, grow.Events.OfType<DotSpawned>().Count());
        Assert.Equal(25, h.World.Snapshot.Dots.Count(d => d.Kind == DotKind.Drifter));

        await h.JoinAsync("human");
        await h.StepAsync(new SetDriftersCommand(10));
        Assert.Equal(10, h.World.Snapshot.Dots.Count(d => d.Kind == DotKind.Drifter));
        Assert.True(h.World.Snapshot.TryGet("human", out _));

        await h.StepAsync(new SetDriftersCommand(-5));
        Assert.Equal("human", Assert.Single(h.World.Snapshot.Dots).Id);
    }

    [Fact]
    public async Task Configured_drifters_appear_on_the_first_tick()
    {
        var h = new ArenaHarness(ArenaHarness.Quiet with { Drifters = 12 });

        await h.StepAsync();

        Assert.Equal(12, h.World.Snapshot.Dots.Count);
        Assert.All(h.World.Snapshot.Dots, d => Assert.Equal(DotKind.Drifter, d.Kind));
        Assert.Equal(12, h.World.Snapshot.Dots.Select(d => d.Id).Distinct(StringComparer.Ordinal).Count());
    }
}
