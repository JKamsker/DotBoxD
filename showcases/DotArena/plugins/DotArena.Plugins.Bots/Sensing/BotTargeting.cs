namespace DotArena.Plugins.Bots.Sensing;

/// <summary>
/// The representative bot workload: pick an attack target and the nearest dot from publicly observable state.
/// Priority prefers dots that just survived a fight (0), then freshly respawned dots (1), then anyone (2); ties
/// go to the closer dot, then to the host's nearest-first order. The worker-side modes call this method; the
/// pushdown kernel (<see cref="TargetSelectionKernel"/>) implements the same rule as host-side IR, and the
/// tests assert all three modes agree.
/// </summary>
public static class BotTargeting
{
    public static BotSelection Select(BotSelf self, IReadOnlyList<DotPublicState> nearby)
    {
        var targetId = "";
        var targetX = 0;
        var targetY = 0;
        var targetDist = int.MaxValue;
        var targetPriority = 3;
        var nearestId = "";
        var nearestX = 0;
        var nearestY = 0;
        var nearestDist = int.MaxValue;
        var count = 0;
        foreach (var dot in nearby)
        {
            if (!dot.Alive)
            {
                continue;
            }

            count++;
            var dist = DistSq(self.X, self.Y, dot.X, dot.Y);
            if (dist < nearestDist)
            {
                nearestId = dot.Id;
                nearestX = dot.X;
                nearestY = dot.Y;
                nearestDist = dist;
            }

            var priority = Priority(dot.RecentlyFought, dot.JustSpawned);
            if (priority < targetPriority || (priority == targetPriority && dist < targetDist))
            {
                targetId = dot.Id;
                targetX = dot.X;
                targetY = dot.Y;
                targetDist = dist;
                targetPriority = priority;
            }
        }

        return new BotSelection(
            self.Id, self.X, self.Y, self.Power, self.CooldownReady, self.AttackRange,
            targetId, targetX, targetY, targetDist, targetPriority,
            nearestId, nearestX, nearestY, nearestDist, count);
    }

    public static int Priority(bool recentlyFought, bool justSpawned)
        => recentlyFought ? 0 : justSpawned ? 1 : 2;

    public static int DistSq(int x1, int y1, int x2, int y2)
    {
        var dx = x1 - x2;
        var dy = y1 - y2;
        return (dx * dx) + (dy * dy);
    }

    /// <summary>Order-sensitive FNV-1a hash over every selection field, to compare the modes' outputs.</summary>
    public static long Checksum(IReadOnlyList<BotSelection> selections)
    {
        unchecked
        {
            var hash = (long)14695981039346656037UL;
            foreach (var selection in selections)
            {
                foreach (var ch in selection.ToString())
                {
                    hash = (hash ^ ch) * 1099511628211L;
                }
            }

            return hash;
        }
    }
}
