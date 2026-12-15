namespace DotArena.Engine.Simulation;

/// <summary>
/// The host-native baseline bot so the base game is playable with zero plugins installed. Drifters wander and
/// occasionally pick a fight with whoever is nearest — they know nothing about power. All randomness comes from
/// the world's seeded generator, so a drifter population replays identically.
/// </summary>
internal sealed class DrifterBrain(WorldState world)
{
    private long _sequence;

    public void Think(ArenaSnapshot previous, List<AttackCommand> attacks)
    {
        var rng = world.Random;
        var turnChance = world.Config.TickRate * 2;
        var attackChance = world.Config.TickRate * 4;
        foreach (var dot in world.Dots)
        {
            if (dot.Kind != DotKind.Drifter || !dot.Alive)
            {
                continue;
            }

            if (rng.Next(turnChance) == 0)
            {
                Steer(dot, rng);
            }

            if (dot.CoolingDown(world.Tick) || rng.Next(attackChance) != 0)
            {
                continue;
            }

            var near = previous.Within((int)dot.X, (int)dot.Y, world.EffectiveRange(dot), 1, dot.Id);
            if (near.Count == 1)
            {
                attacks.Add(new AttackCommand(dot.Id, near[0].Id, ++_sequence));
            }
        }
    }

    public static void Steer(Dot dot, Random rng)
    {
        if (rng.Next(5) == 0)
        {
            dot.DirX = 0;
            dot.DirY = 0;
            return;
        }

        var angle = rng.NextDouble() * Math.PI * 2;
        dot.DirX = Math.Cos(angle);
        dot.DirY = Math.Sin(angle);
    }

    /// <summary>Adds or removes drifters to reach <paramref name="target"/>; removal takes the newest first.</summary>
    public void Reconcile(int target, List<ArenaEvent> events)
    {
        var current = world.Dots.Count(d => d.Kind == DotKind.Drifter);
        var next = world.Dots.Where(d => d.Kind == DotKind.Drifter).Select(d => d.Id).ToHashSet(StringComparer.Ordinal);
        var counter = 0;
        while (current < target)
        {
            string id;
            do
            {
                id = "d-" + (++counter).ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
            while (next.Contains(id) || world.Find(id) is not null);

            var dot = new Dot(id, "drifter", DotKind.Drifter, controllerId: null);
            world.Add(dot);
            world.Spawn(dot);
            Steer(dot, world.Random);
            next.Add(id);
            events.Add(new DotSpawned(dot.Id, (int)dot.X, (int)dot.Y));
            current++;
        }

        for (var i = world.Dots.Count - 1; i >= 0 && current > target; i--)
        {
            if (world.Dots[i].Kind == DotKind.Drifter)
            {
                world.Remove(world.Dots[i].Id);
                current--;
            }
        }
    }
}
