using System.Diagnostics;
using DotArena.Contracts.Ipc;

namespace DotArena.Plugins.Bots.Sensing;

/// <summary>One sensing pass: the selections plus what it cost from the worker's point of view.</summary>
public sealed record SensingPass(IReadOnlyList<BotSelection> Selections, int RoundTrips, double ElapsedMs);

/// <summary>
/// The comparable ways to run the same workload (see <see cref="SensingModes"/>). Same input ids, same radius, same
/// selection rule, same output — only where the logic runs and how often the process boundary is crossed differ.
/// Every mode sends whatever it can at the same time, so a slow link costs each one only the waits it cannot avoid.
/// </summary>
public static class Sensors
{
    /// <summary>
    /// Bots per batched/pushdown call. Bounds each call's payload and each sandboxed invocation's budget use; the
    /// same chunking applies to both batched modes so they stay comparable.
    /// </summary>
    public const int ChunkSize = 64;

    /// <summary>Bots the simple-API modes sense at once, so their calls stay below the peer's pending-request limit.</summary>
    private const int BotsAtOnce = 256;

    public static async Task<SensingPass> RunAsync(IArenaWorld server, int mode, IReadOnlyList<string> botIds, int radius)
    {
        var started = Stopwatch.GetTimestamp();
        var (selections, roundTrips) = mode switch
        {
            SensingModes.PerEntityRpc => await InGroupsAsync(botIds, group => PerEntityAsync(server, group, radius)),
            SensingModes.TunedPerEntityRpc => await InGroupsAsync(botIds, group => TunedPerEntityAsync(server, group, radius)),
            SensingModes.BatchedRpc => await InChunksAsync(botIds, chunk => BatchedAsync(server, chunk, radius)),
            _ => await InChunksAsync(botIds, chunk => PushdownAsync(server, chunk, radius))
        };
        return new SensingPass(selections, roundTrips, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
    }

    /// <summary>
    /// The simple API, used the straightforward way: each bot reads itself, then its nearby ids, then every nearby
    /// dot's public state. All bots run at once, so a pass waits for three round trips in a row however many bots
    /// there are. Logic runs in the worker.
    /// </summary>
    private static async Task<(List<BotSelection>, int)> PerEntityAsync(IArenaWorld server, IReadOnlyList<string> botIds, int radius)
    {
        var senses = await Task.WhenAll(botIds.Select(async botId =>
        {
            var self = await server.Bots.GetSelfAsync(botId);
            if (!self.Alive)
            {
                return (Selection: null, RoundTrips: 1);
            }

            var ids = await server.Dots.NearbyAsync(botId, radius);
            var states = await Task.WhenAll(ids.Select(id => server.Dots.GetPublicAsync(id).AsTask()));
            return (Selection: (BotSelection?)BotTargeting.Select(self, states), RoundTrips: 2 + ids.Count);
        }));
        return ([.. senses.Select(s => s.Selection).OfType<BotSelection>()], senses.Sum(s => s.RoundTrips));
    }

    /// <summary>
    /// The simple API with the least waiting it allows: nearby ids are requested before knowing whether the bot is
    /// alive, and each nearby dot is read once for all bots. Two round trips in a row remain, because which dots to
    /// read depends on the first answers.
    /// </summary>
    private static async Task<(List<BotSelection>, int)> TunedPerEntityAsync(IArenaWorld server, IReadOnlyList<string> botIds, int radius)
    {
        var selfCalls = Task.WhenAll(botIds.Select(id => server.Bots.GetSelfAsync(id).AsTask()));
        var nearbyCalls = Task.WhenAll(botIds.Select(id => server.Dots.NearbyAsync(id, radius).AsTask()));
        var selves = await selfCalls;
        var nearby = await nearbyCalls;
        var dotIds = nearby.SelectMany(ids => ids).Distinct(StringComparer.Ordinal).ToArray();
        var states = await Task.WhenAll(dotIds.Select(id => server.Dots.GetPublicAsync(id).AsTask()));
        var stateOf = dotIds.Zip(states).ToDictionary(p => p.First, p => p.Second, StringComparer.Ordinal);
        var selections = selves.Zip(nearby)
            .Where(bot => bot.First.Alive)
            .Select(bot => BotTargeting.Select(bot.First, [.. bot.Second.Select(id => stateOf[id])]));
        return ([.. selections], (2 * botIds.Count) + dotIds.Length);
    }

    /// <summary>
    /// An endpoint the host author built for exactly this plugin: one call per chunk returns raw nearby state for
    /// every bot; logic runs in the worker.
    /// </summary>
    private static async Task<(List<BotSelection>, int)> BatchedAsync(IArenaWorld server, string[] chunk, int radius)
    {
        var senses = await server.Bots.SenseBatchAsync([.. chunk], radius);
        return ([.. senses.Where(s => s.Self.Alive).Select(s => BotTargeting.Select(s.Self, s.Nearby))], 1);
    }

    /// <summary>
    /// DotBoxD pushdown: the plugin's own kernel runs next to the data and loops over the same simple API; one call
    /// per chunk, and only selections come back.
    /// </summary>
    private static async Task<(List<BotSelection>, int)> PushdownAsync(IArenaWorld server, string[] chunk, int radius)
        => (await server.Bots.SelectTargetsAsync([.. chunk], radius), 1);

    private static async Task<(List<BotSelection>, int)> InChunksAsync(
        IReadOnlyList<string> botIds, Func<string[], Task<(List<BotSelection> Selections, int RoundTrips)>> sense)
        => Combine(await Task.WhenAll(botIds.Chunk(ChunkSize).Select(sense)));

    private static async Task<(List<BotSelection>, int)> InGroupsAsync(
        IReadOnlyList<string> botIds, Func<string[], Task<(List<BotSelection> Selections, int RoundTrips)>> sense)
    {
        var parts = new List<(List<BotSelection>, int)>();
        foreach (var group in botIds.Chunk(BotsAtOnce))
        {
            parts.Add(await sense(group));
        }

        return Combine(parts);
    }

    private static (List<BotSelection>, int) Combine(IReadOnlyList<(List<BotSelection> Selections, int RoundTrips)> parts)
        => ([.. parts.SelectMany(p => p.Selections)], parts.Sum(p => p.RoundTrips));
}
