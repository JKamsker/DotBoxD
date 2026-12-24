using DotArena.Plugins.Bots.Sensing;

namespace DotArena.Plugins.Bots.Behaviors;

/// <summary>
/// Bot behaviors. Each decides from the same evidence a human has — positions, cooldown rings, recent fights,
/// fresh respawns, its own power — never from opponents' hidden power.
/// </summary>
public static class BotBrains
{
    public const string Hunter = "hunter";
    public const string Coward = "coward";
    public const string Opportunist = "opportunist";

    public static IReadOnlyList<string> All { get; } = [Hunter, Coward, Opportunist];

    public static BotIntent Decide(string behavior, BotSelection s, int ownPower, SightingBoard sightings, Random rng)
        => behavior switch
        {
            Hunter => HunterDecide(s, ownPower, rng),
            Coward => CowardDecide(s, rng),
            Opportunist => OpportunistDecide(s, sightings, rng),
            _ => Wander(s.BotId, rng)
        };

    /// <summary>Hunter: chase the best target; strike weakened or fresh dots, or anyone once strong.</summary>
    private static BotIntent HunterDecide(BotSelection s, int ownPower, Random rng)
    {
        if (s.TargetId.Length == 0)
        {
            return Wander(s.BotId, rng);
        }

        var inRange = s.TargetDistSq <= s.AttackRange * s.AttackRange;
        var worthIt = s.TargetPriority <= 1 || ownPower >= 220;
        var attack = inRange && worthIt && s.CooldownReady ? s.TargetId : "";
        return Toward(s.BotId, s.SelfX, s.SelfY, s.TargetX, s.TargetY, attack);
    }

    /// <summary>Coward: keep away from whoever is closest; only finish off a dot that just fought.</summary>
    private static BotIntent CowardDecide(BotSelection s, Random rng)
    {
        if (s.NearestId.Length > 0 && s.NearestDistSq < 260 * 260)
        {
            var attack = s.TargetPriority == 0 && s.CooldownReady && s.TargetDistSq <= s.AttackRange * s.AttackRange
                ? s.TargetId
                : "";
            return Toward(s.BotId, s.NearestX, s.NearestY, s.SelfX, s.SelfY, attack);
        }

        return Wander(s.BotId, rng);
    }

    /// <summary>
    /// Opportunist: react to combat sightings pushed from the host and pounce on the survivor. A sighting is where
    /// the fight was, up to a few seconds ago, so the bot heads there but strikes only once this round's sensing
    /// confirms the survivor is alive and in range where it is now (it is this round's target or nearest dot).
    /// </summary>
    private static BotIntent OpportunistDecide(BotSelection s, SightingBoard sightings, Random rng)
    {
        if (sightings.Closest(s.SelfX, s.SelfY, maxDistance: 700, excludeId: s.BotId) is { } sighting)
        {
            var (x, y, confirmed) = sighting.DotId == s.TargetId ? (s.TargetX, s.TargetY, true)
                : sighting.DotId == s.NearestId ? (s.NearestX, s.NearestY, true)
                : (sighting.X, sighting.Y, false);
            var inRange = BotTargeting.DistSq(s.SelfX, s.SelfY, x, y) <= s.AttackRange * s.AttackRange;
            var attack = confirmed && inRange && s.CooldownReady ? sighting.DotId : "";
            return Toward(s.BotId, s.SelfX, s.SelfY, x, y, attack);
        }

        return CowardDecide(s, rng);
    }

    private static BotIntent Toward(string botId, int fromX, int fromY, int toX, int toY, string attack)
    {
        var dx = toX - fromX;
        var dy = toY - fromY;
        var length = Math.Max(1.0, Math.Sqrt((dx * (double)dx) + (dy * (double)dy)));
        return new BotIntent(botId, (int)(dx * 100 / length), (int)(dy * 100 / length), attack);
    }

    private static BotIntent Wander(string botId, Random rng)
        => new(botId, rng.Next(-100, 101), rng.Next(-100, 101), "");
}
