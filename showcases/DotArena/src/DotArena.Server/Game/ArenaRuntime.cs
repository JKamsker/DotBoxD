using DotArena.Server.Clients;
using DotArena.Server.Operator;
using DotArena.Server.Plugins.Hosting;
using DotArena.Server.Plugins.Lifecycle;
using DotArena.Server.Plugins.Services;
using DotArena.Server.Plugins.State;
using DotBoxD.Hosting.Execution;
using DotBoxD.Kernels;
using DotBoxD.Kernels.Policies;
using DotBoxD.Plugins;
using DotBoxD.Plugins.Indexing;

namespace DotArena.Server.Game;

/// <summary>
/// The composition root: one authoritative world, one DotBoxD <see cref="PluginServer"/> whose sandbox host
/// bindings are derived from the <see cref="IArenaWorld"/> contract, and one supervisor per configured plugin.
/// </summary>
public sealed class ArenaRuntime : IAsyncDisposable
{
    public ArenaRuntime(ArenaConfig config, DotArenaOptions options)
    {
        Options = options;
        var plugins = options.EffectivePlugins();
        // A plugin's name is its identity: its grants, its reserved perks and behaviors, and its kernel id namespace.
        if (plugins.Any(p => p.Name is not { Length: > 0 and <= 64 }) ||
            plugins.Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() != plugins.Count)
        {
            throw new InvalidOperationException("Every configured plugin needs a unique name of 1 to 64 characters.");
        }

        // Before anything that needs disposing: a machine without the required sandbox fails here.
        Isolation = WorkerIsolation.Create(options.WorkerIsolation);
        Metrics = new ArenaMetrics();
        Gate = new SimulationGate();
        Hints = new ScanHints();
        Perks = new PerkCatalog(options.ApprovedPerks, plugins.SelectMany(p => p.Perks.Select(id => KeyValuePair.Create(id, p.Name))));
        Panels = new UiPanelRegistry(Perks);
        Limits = new ArenaLimits();
        var perkRules = new PerkHookRules(Perks, Metrics, Limits.PerkTickBudget);
        World = new ArenaWorld(config, perkRules);
        Bots = new BotDirector(World, Gate, Metrics, plugins.SelectMany(p => p.Behaviors.Select(b => KeyValuePair.Create(b, p.Name))))
        {
            WorkerPing = options.SimulatedPing
        };
        foreach (var (behavior, count) in options.Bots)
        {
            Bots.SetDesired(behavior, count);
        }

        Services = new ArenaServices(World, Hints, Perks, Bots, Metrics);
        Server = PluginServer.Create(
            messages: null,
            configureHost: b => b.AddBindingsFrom<IArenaWorld>(
                new ArenaWorldAccess(Services, static () => CallerContext.Current, countRpc: false)),
            defaultPolicy: SandboxPolicyBuilder.Create().WithFuel(100_000).WithMaxHostCalls(100).Build(),
            executionMode: ExecutionMode.Compiled,
            onSubscriptionFault: f => Metrics.Fault("subscription " + f.EventType.Name, f.Exception.Message),
            // A hook fault is logged under the plugin that installed the kernel, so one plugin's faults neither
            // use up another's log budget nor hide which plugin is failing.
            onResultHookFault: f => Metrics.Fault(
                (f.Kernel is { } kernel && Owners.NameOf(kernel) is { } owner ? owner : "host") + " result hook " + f.EventType.Name,
                f.Exception.Message),
            // ArenaControlService enforces these first with its own messages; the framework limits are the backstop.
            sessionOptions: Limits.SessionOptions(kernelIdNamespace: null));
        KernelWiring.RegisterEvents(Server);
        perkRules.Attach(Server, Owners);

        var context = new PluginHostContext(Server, Index, Services, Panels, Limits, Metrics, Gate, Isolation, Owners, options.SimulatedPing);
        Plugins = [.. options.EffectivePlugins().Select(p => new PluginSupervisor(
            context,
            new PluginDefinition(p.Name, p.Project, p.DllPath, p.Grants)))];
        Players = new PlayerRegistry(this);
        Loop = new GameLoop(this);
    }

    public DotArenaOptions Options { get; }
    public ArenaMetrics Metrics { get; }
    public SimulationGate Gate { get; }
    public ArenaLimits Limits { get; }
    public WorkerIsolation Isolation { get; }
    public ScanHints Hints { get; }
    public PerkCatalog Perks { get; }
    public UiPanelRegistry Panels { get; }
    public ArenaWorld World { get; }
    public BotDirector Bots { get; }
    public ArenaServices Services { get; }
    public PluginServer Server { get; }
    public EventIndexRegistry Index { get; } = new();
    public KernelOwners Owners { get; } = new();
    public IReadOnlyList<PluginSupervisor> Plugins { get; }
    public PlayerRegistry Players { get; }
    public GameLoop Loop { get; }

    public PluginSupervisor? Plugin(string name)
        => Plugins.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.Ordinal));

    public async Task StartPluginsAsync()
    {
        foreach (var plugin in Plugins)
        {
            try
            {
                await plugin.StartAsync().ConfigureAwait(false);
            }
            // Whatever one plugin's start fails with (a worker that exits or fails its handshake on purpose included),
            // the plugins after it still start.
            catch (Exception ex)
            {
                Metrics.Lifecycle.Add($"{plugin.Name}: failed to start: {ex.Message}");
                Console.Error.WriteLine($"[dotarena] plugin '{plugin.Name}' failed to start: {ex.Message}");
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var plugin in Plugins)
        {
            await plugin.StopAsync().ConfigureAwait(false);
        }

        Server.Dispose();
    }
}
