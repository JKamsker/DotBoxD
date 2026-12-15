using System.Globalization;
using DotArena.Engine;
using DotArena.Engine.Rules;
using DotArena.Engine.Simulation;
using DotArena.Tests.Engine.TestSupport;

namespace DotArena.Tests.Engine.Simulation;

public sealed class ReplayTests
{
    private const int Ticks = 200;

    [Fact]
    public async Task Same_seed_and_command_log_replay_to_an_identical_world()
    {
        var first = await RunAsync(seed: 42);
        var second = await RunAsync(seed: 42);

        Assert.True(first.Combats > 10, "the scripted run should contain real combat, got " + first.Combats);
        Assert.Equal(Ticks, first.Tick);
        Assert.Equal(first.Dots.Count, second.Dots.Count);
        Assert.Equal(first.Dots, second.Dots);
        Assert.Equal(first.Events, second.Events);
    }

    [Fact]
    public async Task A_different_seed_produces_a_different_world()
    {
        var first = await RunAsync(seed: 42);
        var other = await RunAsync(seed: 43);

        Assert.NotEqual(first.Dots, other.Dots);
    }

    private static async Task<RunResult> RunAsync(int seed)
    {
        var perks = new FakePerkRules()
            .Add("fast", stats: new StatDelta(40, 0, 0, 0))
            .Add("thorns", asDefender: new CombatDelta(0, 10, 0));
        var config = new ArenaConfig { Seed = seed, Drifters = 50, Width = 800, Height = 800 };
        var world = new ArenaWorld(config, perks);
        var events = new List<string>();
        var combats = 0;
        long sequence = 0;
        for (var tick = 1; tick <= Ticks; tick++)
        {
            foreach (var command in Script(tick, ref sequence))
            {
                world.Enqueue(command);
            }

            var result = await world.StepAsync();
            combats += result.Events.OfType<CombatResolved>().Count();
            events.AddRange(result.Events.Select(e => result.Tick.ToString(CultureInfo.InvariantCulture) + ":" + Describe(e)));
        }

        var snapshot = world.Snapshot;
        return new RunResult(snapshot.Tick, [.. snapshot.Dots.Select(Describe)], events, combats);
    }

    private static List<ArenaCommand> Script(int tick, ref long sequence)
    {
        var commands = new List<ArenaCommand>();
        if (tick == 1)
        {
            commands.Add(new JoinCommand("h1", "one", DotKind.Human, "c1"));
            commands.Add(new JoinCommand("h2", "two", DotKind.Human, "c2"));
            commands.Add(new JoinCommand("h3", "three", DotKind.PluginBot, "plugin"));
        }

        if (tick == 3)
        {
            commands.Add(new LoadoutCommand("h1", ["fast", "thorns"]));
            commands.Add(new LoadoutCommand("h3", ["thorns"]));
        }

        if (tick % 25 == 2)
        {
            var angle = tick / 25.0;
            commands.Add(new MoveCommand("h1", Math.Cos(angle), Math.Sin(angle)));
            commands.Add(new MoveCommand("h2", -Math.Sin(angle), Math.Cos(angle)));
            commands.Add(new MoveCommand("h3", 1, -1));
        }

        if (tick % 7 == 0)
        {
            commands.Add(new AttackCommand("h1", "h2", ++sequence));
            commands.Add(new AttackCommand("h2", "d-" + ((tick % 50) + 1).ToString(CultureInfo.InvariantCulture), ++sequence));
            commands.Add(new AttackCommand("h3", "h1", ++sequence));
        }

        if (tick == 120)
        {
            commands.Add(new SetDriftersCommand(30));
        }

        if (tick == 150)
        {
            commands.Add(new SetDriftersCommand(60));
            commands.Add(new LeaveCommand("h2"));
        }

        return commands;
    }

    private static string Describe(DotState d)
        => string.Join(
            '|',
            d.Id,
            d.Name,
            d.Kind,
            d.ControllerId ?? "-",
            d.X,
            d.Y,
            d.Power,
            d.Alive,
            d.CoolingDown,
            d.RecentlyFought,
            d.JustSpawned,
            d.CooldownRemainingTicks,
            d.CooldownTotalTicks,
            d.RespawnRemainingTicks,
            d.AttackRange,
            d.Speed,
            d.GrowthMilliPerSecond,
            string.Join(',', d.Loadout),
            d.PendingLoadout is null ? "-" : string.Join(',', d.PendingLoadout));

    private static string Describe(ArenaEvent e)
        => e is LoadoutChanged changed
            ? "loadout:" + changed.DotId + ":" + string.Join(',', changed.Active) + ":" + changed.Deferred
            : e.ToString();

    private sealed record RunResult(int Tick, List<string> Dots, List<string> Events, int Combats);
}
