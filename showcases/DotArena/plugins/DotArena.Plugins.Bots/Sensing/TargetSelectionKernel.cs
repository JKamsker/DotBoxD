namespace DotArena.Plugins.Bots.Sensing;

/// <summary>
/// The pushdown version of <see cref="BotTargeting.Select"/>: a plugin-defined batch operation grafted onto
/// <see cref="IBotControl"/> as <c>SelectTargetsAsync</c>. One round trip carries the bot ids in; the loop, the
/// world reads and the selection run host-side as validated, fuel-metered IR; only one compact
/// <see cref="BotSelection"/> per bot comes back. The host still enforces ownership (unowned or dead bots yield
/// nothing) and exposes only the publicly observable data the worker could read itself.
/// </summary>
[ServerExtension(typeof(IBotControl))]
public sealed partial class TargetSelectionKernel
{
    private readonly IArenaWorld _world;

    public TargetSelectionKernel(IArenaWorld world) => _world = world;

    [ServerExtensionMethod]
    public async ValueTask<List<BotSelection>> SelectTargetsAsync(List<string> botIds, int radius, HookContext ctx)
    {
        var results = new List<BotSelection>();
        foreach (var botId in botIds)
        {
            var self = await _world.Bots.GetSelfAsync(botId);
            if (self.Alive)
            {
                var nearbyIds = await _world.Dots.NearbyAsync(botId, radius);
                var targetId = "";
                var targetX = 0;
                var targetY = 0;
                var targetDist = 2147483647;
                var targetPriority = 3;
                var nearestId = "";
                var nearestX = 0;
                var nearestY = 0;
                var nearestDist = 2147483647;
                var count = 0;
                foreach (var dotId in nearbyIds)
                {
                    var dot = await _world.Dots.GetPublicAsync(dotId);
                    if (dot.Alive)
                    {
                        count++;
                        var dx = self.X - dot.X;
                        var dy = self.Y - dot.Y;
                        var dist = (dx * dx) + (dy * dy);
                        if (dist < nearestDist)
                        {
                            nearestId = dot.Id;
                            nearestX = dot.X;
                            nearestY = dot.Y;
                            nearestDist = dist;
                        }

                        var priority = 2;
                        if (dot.JustSpawned)
                        {
                            priority = 1;
                        }

                        if (dot.RecentlyFought)
                        {
                            priority = 0;
                        }

                        if (priority < targetPriority || (priority == targetPriority && dist < targetDist))
                        {
                            targetId = dot.Id;
                            targetX = dot.X;
                            targetY = dot.Y;
                            targetDist = dist;
                            targetPriority = priority;
                        }
                    }
                }

                results.Add(new BotSelection(
                    self.Id, self.X, self.Y, self.Power, self.CooldownReady, self.AttackRange,
                    targetId, targetX, targetY, targetDist, targetPriority,
                    nearestId, nearestX, nearestY, nearestDist, count));
            }
        }

        return results;
    }
}
