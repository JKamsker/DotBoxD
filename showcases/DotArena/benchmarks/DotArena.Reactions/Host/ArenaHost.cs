using System.Diagnostics;
using DotArena.Engine;
using DotArena.Server.Game;
using DotArena.Server.Operator;
using DotArena.Server.Plugins.Hosting;
using DotArena.Server.Plugins.Lifecycle;
using DotArena.Server.Plugins.Services;
using DotArena.Server.Plugins.State;
using DotBoxD.Hosting.Execution;
using DotBoxD.Kernels;
using DotBoxD.Plugins;
using DotBoxD.Pushdown.Services;
using DotBoxD.Services.Generated;
using DotBoxD.Services.Peer;
using DotBoxD.Services.Transport;
using DotBoxD.Transports.NamedPipes;

namespace DotArena.Reactions.Host;

/// <summary>
/// The arena with one plugin and without the game's limits. The world, its simple API and the capability checks are
/// the game's own. The limits that protect a running game from a plugin (frames and bytes per second, host time, small
/// per-event budgets) are left out or raised, so that a load test shows what each approach can do and not where the
/// game would have stopped it. The world does not move, so every approach gives the same advice.
/// </summary>
internal sealed class ArenaHost : IAsyncDisposable
{
    /// <summary>How many different dots the player's requests come from, in turn.</summary>
    public const int Places = 10;

    private static readonly SandboxBudget s_budget = new(100_000_000, 1_000_000, 10_000_000, TimeSpan.FromSeconds(30));

    private readonly PluginGrants _grants = new("advisor", [ArenaCapabilities.DotNearby, ArenaCapabilities.DotPublic]);
    private readonly PlayerMessages _messages;
    private readonly ArenaServices _services;
    private readonly PluginServer _server;
    private PluginConnectionHost<PluginControl>? _plugin;
    private Process? _worker;

    private ArenaHost(ArenaWorld world, PlayerMessages messages)
    {
        _messages = messages;
        var metrics = new ArenaMetrics();
        _services = new ArenaServices(world, new ScanHints(), new PerkCatalog([]), new BotDirector(world, new SimulationGate(), metrics), metrics);
        _server = PluginServer.Create(
            messages: null,
            configureHost: b => b.AddBindingsFrom<IArenaWorld>(new ArenaWorldAccess(_services, () => _grants, countRpc: false)),
            executionMode: ExecutionMode.Compiled,
            onSubscriptionFault: f => messages.EventFailed(f.Exception));
        _server.Events.Resolve<AdviceRequestedEvent>();

        // Players who stand where there is the most to look at.
        var snapshot = world.Snapshot;
        Players = [.. snapshot.Dots.Where(d => d.Alive)
            .OrderByDescending(d => snapshot.Nearby(d.Id, 600).Count).ThenBy(d => d.Id, StringComparer.Ordinal)
            .Take(Places).Select(d => d.Id)];
    }

    public IReadOnlyList<string> Players { get; }

    /// <summary>CPU time the plugin worker has used.</summary>
    public TimeSpan WorkerCpu
    {
        get
        {
            _worker?.Refresh();
            return _worker?.TotalProcessorTime ?? TimeSpan.Zero;
        }
    }

    public static async Task<ArenaHost> StartAsync(Reaction reaction, TimeSpan pluginPing, PlayerMessages messages)
    {
        var world = new ArenaWorld(new ArenaConfig { Drifters = 400, MaxNearbyResults = 64 });
        for (var i = 0; i < 20; i++)
        {
            await world.StepAsync();
        }

        var host = new ArenaHost(world, messages);
        if (reaction != Reaction.None)
        {
            await host.StartPluginAsync(reaction, pluginPing);
        }

        return host;
    }

    /// <summary>What the player did reaches the server, which tells its plugins.</summary>
    public void Raise(AdviceRequestedEvent e) => _server.Subscriptions.Publish(e);

    public async ValueTask DisposeAsync()
    {
        if (_plugin is not null)
        {
            (await _plugin.Connected).Shutdown();
            await _worker!.WaitForExitAsync();
            await _plugin.DisposeAsync();
            _worker.Dispose();
        }

        _server.Dispose();
    }

    private async Task StartPluginAsync(Reaction reaction, TimeSpan ping)
    {
        var pipe = "dotarena-reactions-" + Guid.NewGuid().ToString("N");
        await using var transport = new NamedPipeServerTransport(pipe);
        await transport.StartAsync();
        _worker = Process.Start("dotnet", [typeof(ArenaHost).Assembly.Location, Program.WorkerArgument, pipe, reaction.ToString()]);
        var connecting = transport.AcceptAsync();
        if (await Task.WhenAny(connecting, _worker.WaitForExitAsync()) != connecting)
        {
            throw new InvalidOperationException("The plugin worker ended before it connected.");
        }

        var channel = SimulatedLink.Wrap(await connecting, ping);
        _plugin = await PluginConnectionHost<PluginControl>.StartAsync(
            _server,
            new SingleConnectionServerTransport(channel, ownsConnection: true),
            (peer, session) =>
            {
                var control = new PluginControl(_server, session, _grants, s_budget, peer.GetPluginEventCallback());
                peer.ProvideArenaPluginControlService(control);
                peer.ProvideArenaWorld(new ArenaWorldAccess(_services, () => _grants, countRpc: true));
                peer.ProvidePlayerMessages(_messages);
                return control;
            },
            new RpcPeerOptions(DotBoxD.Pushdown.Services.PluginPeerOptions.CreateDefault()) { MaxPendingOutboundFrames = int.MaxValue });
        await (await _plugin.Connected).Ready;
    }
}
