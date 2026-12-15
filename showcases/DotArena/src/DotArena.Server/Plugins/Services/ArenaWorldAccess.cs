using DotArena.Server.Game;
using DotArena.Server.Operator;
using DotArena.Server.Plugins.Hosting;
using DotArena.Server.Plugins.State;

namespace DotArena.Server.Plugins.Services;

/// <summary>The host services the world surface reads from. Every read goes to the latest immutable snapshot.</summary>
public sealed record ArenaServices(
    ArenaWorld World,
    ScanHints Hints,
    PerkCatalog Perks,
    BotDirector Bots,
    ArenaMetrics Metrics);

/// <summary>
/// The host's implementation of <see cref="IArenaWorld"/>. One instance per plugin connection serves that
/// plugin's RPC calls (caller fixed to its grants); one shared instance backs the sandbox host bindings (caller
/// taken from <see cref="CallerContext"/>, i.e. whichever plugin's server extension is running). Either way the
/// same rules apply: capability check, ownership check, and only observable data leaves.
/// </summary>
public sealed class ArenaWorldAccess : IArenaWorld
{
    public ArenaWorldAccess(ArenaServices services, Func<PluginGrants?> caller, bool countRpc)
    {
        var gatekeeper = new ArenaGatekeeper(services, caller, countRpc);
        Dots = new DotControl(gatekeeper);
        Bots = new BotControl(gatekeeper);
    }

    public IDotControl Dots { get; }

    public IBotControl Bots { get; }

    private sealed class DotControl(ArenaGatekeeper gate) : IDotControl
    {
        private const int MaxDotIdLength = 64;

        // The handle lives in the connection's instance registry until the plugin disposes it, so its id is checked here:
        // an unbounded id would let 1 024 handles hold gigabytes.
        public IDot Get(string dotId)
            => gate.Metered(ArenaCapabilities.DotHandle, "Dots.Get", _ => dotId is { Length: > 0 and <= MaxDotIdLength }
                ? new DotHandle(gate, dotId)
                : throw new ArgumentException("Dot ids are 1-" + MaxDotIdLength + " characters.", nameof(dotId)));

        public ValueTask<List<string>> NearbyAsync(string observerId, int radius)
            => ValueTask.FromResult(gate.Metered(ArenaCapabilities.DotNearby, "Dots.NearbyAsync",
                _ => gate.Snapshot.Nearby(observerId, radius).Select(d => d.Id).ToList()));

        public ValueTask<DotPublicState> GetPublicAsync(string dotId)
            => ValueTask.FromResult(gate.Metered(ArenaCapabilities.DotPublic, "Dots.GetPublicAsync",
                _ => ArenaGatekeeper.Public(gate.Snapshot, dotId)));

        public ValueTask<bool> RevealBandAsync(string targetId, string observerId)
            => ValueTask.FromResult(gate.Metered(ArenaCapabilities.ScanReveal, "Dots.RevealBandAsync", caller =>
                gate.Services.Perks.IsOwnedBy(ScanHints.ScannerPerk, caller.PluginName) &&
                gate.Services.Hints.Reveal(gate.Snapshot, observerId, targetId, gate.Services.Perks.IsActive)));
    }

    private sealed class DotHandle(ArenaGatekeeper gate, string id) : IDot
    {
        public string Id { get; } = id;

        public ValueTask<DotPublicState> GetPublicAsync()
            => ValueTask.FromResult(gate.Metered(ArenaCapabilities.DotPublic, "Dot.GetPublicAsync",
                _ => ArenaGatekeeper.Public(gate.Snapshot, Id)));

        public ValueTask<int> GetExactPowerAsync()
        {
            gate.Deny(ArenaCapabilities.ExactPower, "Dot.GetExactPowerAsync");
            throw new UnauthorizedAccessException(
                $"capability '{ArenaCapabilities.ExactPower}' is privileged diagnostics and is not granted to plugins.");
        }

        // A handle holds no resources; the registry entry that a remote dispose releases is the only cost.
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class BotControl(ArenaGatekeeper gate) : IBotControl
    {
        private const int MaxSenseBatch = 256;

        public ValueTask<BotSelf> GetSelfAsync(string botId)
            => ValueTask.FromResult(gate.Metered(ArenaCapabilities.BotSelf, "Bots.GetSelfAsync", caller =>
                gate.Services.Bots.Owns(caller.PluginName, botId)
                ? ArenaGatekeeper.Self(gate.Snapshot, botId)
                : new BotSelf(botId, 0, 0, 0, false, false, 0)));

        public ValueTask<List<BotSense>> SenseBatchAsync(List<string> botIds, int radius)
            => ValueTask.FromResult(gate.Metered(ArenaCapabilities.BotSense, "Bots.SenseBatchAsync", caller => Sense(caller, botIds, radius)));

        private List<BotSense> Sense(PluginGrants caller, List<string> botIds, int radius)
        {
            var snapshot = gate.Snapshot;
            var result = new List<BotSense>();
            // Distinct and capped: a repeated or oversized id list cannot multiply the host's work.
            foreach (var botId in (botIds ?? []).Distinct(StringComparer.Ordinal).Take(MaxSenseBatch))
            {
                if (!gate.Services.Bots.Owns(caller.PluginName, botId))
                {
                    continue;
                }

                var nearby = snapshot.Nearby(botId, radius).Select(d => ArenaGatekeeper.Public(d)).ToList();
                result.Add(new BotSense(ArenaGatekeeper.Self(snapshot, botId), nearby));
            }

            return result;
        }

        public ValueTask<int> SubmitIntentsAsync(List<BotIntent> intents)
            => ValueTask.FromResult(gate.Metered(ArenaCapabilities.BotIntent, "Bots.SubmitIntentsAsync",
                caller => gate.Services.Bots.Submit(caller.PluginName, intents)));
    }

}
