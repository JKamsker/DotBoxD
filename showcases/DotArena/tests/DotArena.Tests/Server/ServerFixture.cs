using DotArena.Contracts;
using DotArena.Contracts.Ipc;
using DotArena.Engine;
using DotArena.Engine.Rules;
using DotArena.Server.Game;
using DotArena.Server.Operator;
using DotArena.Server.Plugins.Hosting;
using DotArena.Server.Plugins.Services;
using DotArena.Server.Plugins.State;
using DotArena.Tests.Engine.TestSupport;

namespace DotArena.Tests.Server;

/// <summary>
/// The host services around a pinned world, without starting a plugin server or any worker. Dots are placed
/// through the engine test harness, then one more tick publishes the snapshot the host services read.
/// </summary>
internal sealed class ServerFixture
{
    public static readonly PerkDescriptor Scanner = new("scanner", "Scanner", "hints");

    private ServerFixture(ArenaHarness harness, PerkCatalog perks)
    {
        Harness = harness;
        Metrics = new ArenaMetrics();
        Perks = perks;
        Gate = new SimulationGate();
        Bots = new BotDirector(harness.World, Gate, Metrics);
        Services = new ArenaServices(harness.World, new ScanHints(), Perks, Bots, Metrics);
    }

    public ArenaHarness Harness { get; }

    public ArenaMetrics Metrics { get; }

    public PerkCatalog Perks { get; }

    public SimulationGate Gate { get; }

    public BotDirector Bots { get; }

    public ArenaServices Services { get; }

    public static async Task<ServerFixture> CreateAsync(params (string Id, int X, int Y, int Power)[] dots)
    {
        var perks = new PerkCatalog(["*"]);
        var harness = await ArenaHarness.CreateAsync(ArenaHarness.Quiet, new CatalogPerks(perks), dots);
        var fixture = new ServerFixture(harness, perks);
        await harness.StepAsync();
        return fixture;
    }

    /// <summary>The RPC-facing world surface for a plugin with exactly <paramref name="capabilities"/>.</summary>
    public IArenaWorld RpcWorld(string plugin, params string[] capabilities)
        => new ArenaWorldAccess(Services, () => new PluginGrants(plugin, capabilities), countRpc: true);

    public static string[] AllPublic =>
    [
        ArenaCapabilities.DotHandle,
        ArenaCapabilities.DotNearby,
        ArenaCapabilities.DotPublic,
        ArenaCapabilities.ScanReveal,
        ArenaCapabilities.BotSelf,
        ArenaCapabilities.BotSense,
        ArenaCapabilities.BotIntent
    ];

    public static ArenaConfig Config => ArenaHarness.Quiet;

    /// <summary>Perks are available exactly when the catalog says so; they have no stat effects.</summary>
    private sealed class CatalogPerks(PerkCatalog catalog) : IPerkRules
    {
        public bool IsAvailable(string perkId) => catalog.IsActive(perkId);

        public ValueTask<StatDelta> EvaluateStatsAsync(StatQuery query, CancellationToken cancellationToken)
            => ValueTask.FromResult(StatDelta.Zero);

        public ValueTask<CombatDelta> EvaluateCombatAsync(CombatQuery query, CancellationToken cancellationToken)
            => ValueTask.FromResult(CombatDelta.Zero);
    }
}
