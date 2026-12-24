namespace DotArena.Reactions.Plugin;

/// <summary>
/// The advice, worked out in the plugin from the server's simple API: the player's position, the ids of the nearby
/// dots, and two reads per dot.
/// </summary>
internal static class WorldReader
{
    private const int SightRadius = 600;
    private const int CrowdRadius = 200;

    public static async Task<Advice> InTurnAsync(IArenaWorld world, AdviceRequestedEvent e)
    {
        var self = await world.Dots.GetPublicAsync(e.PlayerId);
        var ids = await world.Dots.NearbyAsync(e.PlayerId, SightRadius);
        var dots = new List<(DotPublicState Dot, int Crowd)>();
        foreach (var id in ids.Take(e.Candidates))
        {
            var dot = await world.Dots.GetPublicAsync(id);
            dots.Add((dot, (await world.Dots.NearbyAsync(id, CrowdRadius)).Count));
        }

        return Choose(e, self, dots);
    }

    /// <summary>Two waits, whatever the number of dots: which dots to read depends on the first answers.</summary>
    public static async Task<Advice> AtOnceAsync(IArenaWorld world, AdviceRequestedEvent e)
    {
        var selfCall = world.Dots.GetPublicAsync(e.PlayerId).AsTask();
        var ids = await world.Dots.NearbyAsync(e.PlayerId, SightRadius);
        var dots = await Task.WhenAll(ids.Take(e.Candidates).Select(async id =>
        {
            var dot = world.Dots.GetPublicAsync(id).AsTask();
            var around = await world.Dots.NearbyAsync(id, CrowdRadius);
            return (Dot: await dot, Crowd: around.Count);
        }));
        return Choose(e, await selfCall, dots);
    }

    private static Advice Choose(AdviceRequestedEvent e, DotPublicState self, IReadOnlyList<(DotPublicState Dot, int Crowd)> dots)
    {
        var best = dots
            .Where(d => d.Dot.Alive)
            .OrderBy(d => d.Crowd)
            .ThenBy(d => ((self.X - d.Dot.X) * (self.X - d.Dot.X)) + ((self.Y - d.Dot.Y) * (self.Y - d.Dot.Y)))
            .First();
        return new Advice(e.RequestId, best.Dot.Id, best.Crowd, dots.Count);
    }
}
