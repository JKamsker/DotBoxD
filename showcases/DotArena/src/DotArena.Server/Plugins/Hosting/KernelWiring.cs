using DotArena.Contracts.Events;
using DotArena.Contracts.Hooks;
using DotArena.Contracts.Ipc;
using DotBoxD.Plugins;
using DotBoxD.Plugins.Indexing;
using DotBoxD.Plugins.Kernel;
using DotBoxD.Plugins.Runtime.Hooks;

namespace DotArena.Server.Plugins.Hosting;

/// <summary>
/// The host's wiring policy for one plugin connection: which events and hooks DotArena supports, and the
/// remote-local callbacks for that connection. Routing itself (Use / UseProjecting / UseResult …) is the
/// framework router's job.
/// </summary>
internal sealed class KernelWiring
{
    private static readonly string[] s_supported =
    [
        typeof(CombatResolvedEvent).FullName!,
        typeof(DotSpawnedEvent).FullName!,
        "arena.perk.stats",
        "arena.perk.combat",
        nameof(CombatResolvedEvent),
        nameof(DotSpawnedEvent),
        nameof(PerkStatsContext),
        nameof(PerkCombatContext)
    ];

    private readonly PluginServer _server;
    private readonly IPluginEventCallback? _callback;
    private readonly WireOptions _hookOptions;
    private readonly WireOptions _subscriptionOptions;

    public KernelWiring(PluginServer server, EventIndexRegistry index, IPluginEventCallback? callback, TimeSpan pushTimeout)
    {
        _server = server;
        _callback = callback;
        RemoteLocalPush? push = callback is null ? null : callback.OnEventAsync;
        // Hooks never get a plugin callback: they run inside the tick, which must not wait on a plugin process.
        _hookOptions = new WireOptions();
        // A plugin that stops reading its connection cannot hold a delivery forever: each push has a deadline, and the
        // framework also caps how many deliveries one subscription may have in flight.
        _subscriptionOptions = new WireOptions { LocalPush = push, LocalPushTimeout = pushTimeout, IndexRegistry = index };
    }

    public static void RegisterEvents(PluginServer server)
    {
        server.Events.Resolve<CombatResolvedEvent>();
        server.Events.Resolve<DotSpawnedEvent>();
        server.Events.Resolve<PerkStatsContext>();
        server.Events.Resolve<PerkCombatContext>();
    }

    public void ValidateHookRoute(PluginPackage package) => ValidateRoute(package, hook: true);

    public void ValidateSubscriptionRoute(PluginPackage package) => ValidateRoute(package, hook: false);

    private void ValidateRoute(PluginPackage package, bool hook)
    {
        var manifest = package.Manifest;
        var subscribed = manifest.Subscriptions.Count > 0 ? manifest.Subscriptions[0].Event : null;
        if (subscribed is null || !s_supported.Contains(subscribed, StringComparer.Ordinal))
        {
            throw new InvalidOperationException(
                $"Plugin '{manifest.PluginId}' targets unsupported event or hook '{subscribed}'.");
        }

        var needsCallback = manifest.Subscriptions[0].LocalTerminal || manifest.Subscriptions[0].ResultLocalTerminal;
        if (needsCallback && hook)
        {
            throw new InvalidOperationException(
                $"Plugin '{manifest.PluginId}' is a hook with a plugin-side terminal; hooks run inside the tick and must be fully sandboxed.");
        }

        if (needsCallback && _callback is null)
        {
            throw new InvalidOperationException(
                $"Plugin '{manifest.PluginId}' needs a remote local-terminal callback the connection did not provide.");
        }
    }

    public void WireHook(InstalledKernel kernel) => _server.WireHook(kernel, _hookOptions);

    public void WireSubscription(InstalledKernel kernel) => _server.WireSubscription(kernel, _subscriptionOptions);
}
