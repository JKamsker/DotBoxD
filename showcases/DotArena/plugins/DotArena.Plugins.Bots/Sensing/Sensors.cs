using System.Diagnostics;
using DotArena.Contracts.Ipc;

namespace DotArena.Plugins.Bots.Sensing;

/// <summary>One sensing pass: the selections plus what it cost from the worker's point of view.</summary>
public sealed record SensingPass(IReadOnlyList<BotSelection> Selections, int RoundTrips, double ElapsedMs);

/// <summary>
/// The three comparable ways to run the same workload (see <see cref="SensingModes"/>). Same input ids, same
/// radius, same selection rule, same output type — only where the logic runs and how often the process boundary
/// is crossed differ.
/// </summary>
public static class Sensors
{
    /// <summary>
    /// Bots per batched/pushdown call. Bounds each call's payload and each sandboxed invocation's budget use; the
    /// same chunking applies to both batched modes so they stay comparable.
    /// </summary>
    public const int ChunkSize = 64;

    public static async Task<SensingPass> RunAsync(IArenaWorld server, int mode, IReadOnlyList<string> botIds, int radius)
    {
        var started = Stopwatch.GetTimestamp();
        var (selections, roundTrips) = mode switch
        {
            SensingModes.PerEntityRpc => await PerEntityAsync(server, botIds, radius),
            SensingModes.BatchedRpc => await BatchedAsync(server, botIds, radius),
            _ => await PushdownAsync(server, botIds, radius)
        };
        return new SensingPass(selections, roundTrips, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
    }

    /// <summary>
    /// Conventional per-entity RPC. Not a strawman: per bot it reads self + nearby ids, then fetches every nearby
    /// dot's public state concurrently. Logic runs in the worker.
    /// </summary>
    private static async Task<(List<BotSelection>, int)> PerEntityAsync(IArenaWorld server, IReadOnlyList<string> botIds, int radius)
    {
        var selections = new List<BotSelection>(botIds.Count);
        var roundTrips = 0;
        foreach (var botId in botIds)
        {
            var self = await server.Bots.GetSelfAsync(botId);
            roundTrips++;
            if (!self.Alive)
            {
                continue;
            }

            var ids = await server.Dots.NearbyAsync(botId, radius);
            var states = await Task.WhenAll(ids.Select(id => server.Dots.GetPublicAsync(id).AsTask()));
            roundTrips += 1 + ids.Count;
            selections.Add(BotTargeting.Select(self, states));
        }

        return (selections, roundTrips);
    }

    /// <summary>
    /// Conventional batched RPC: one call per chunk returns raw nearby state for every bot; logic runs in the worker.
    /// </summary>
    private static async Task<(List<BotSelection>, int)> BatchedAsync(IArenaWorld server, IReadOnlyList<string> botIds, int radius)
    {
        var selections = new List<BotSelection>(botIds.Count);
        var roundTrips = 0;
        foreach (var chunk in botIds.Chunk(ChunkSize))
        {
            var senses = await server.Bots.SenseBatchAsync([.. chunk], radius);
            roundTrips++;
            foreach (var sense in senses)
            {
                if (sense.Self.Alive)
                {
                    selections.Add(BotTargeting.Select(sense.Self, sense.Nearby));
                }
            }
        }

        return (selections, roundTrips);
    }

    /// <summary>DotBoxD pushdown: one call per chunk into the sandboxed server extension; only selections come back.</summary>
    private static async Task<(List<BotSelection>, int)> PushdownAsync(IArenaWorld server, IReadOnlyList<string> botIds, int radius)
    {
        var selections = new List<BotSelection>(botIds.Count);
        var roundTrips = 0;
        foreach (var chunk in botIds.Chunk(ChunkSize))
        {
            selections.AddRange(await server.Bots.SelectTargetsAsync([.. chunk], radius));
            roundTrips++;
        }

        return (selections, roundTrips);
    }
}
