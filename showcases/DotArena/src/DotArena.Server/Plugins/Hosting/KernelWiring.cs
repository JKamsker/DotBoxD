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

    /// <summary>After an unanswered push, how long later pushes to this plugin fail at once instead of waiting.</summary>
    public static readonly TimeSpan PushCoolDown = TimeSpan.FromSeconds(5);

    private readonly PluginServer _server;
    private readonly IPluginEventCallback? _callback;
    private readonly TimeSpan _pushTimeout;
    private readonly Action<long>? _waited;
    private readonly object _chargeGate = new();
    private long _chargedUntil;
    private long _pushesRefusedUntil;
    private int _pushTimeouts;
    private readonly WireOptions _hookOptions;
    private readonly WireOptions _subscriptionOptions;

    public KernelWiring(
        PluginServer server, EventIndexRegistry index, IPluginEventCallback? callback, TimeSpan pushTimeout, Action<long>? waited = null)
    {
        _waited = waited;
        _server = server;
        _callback = callback;
        _pushTimeout = pushTimeout;
        RemoteLocalPush? push = callback is null ? null : PushAsync;
        // Hooks never get a plugin callback: they run inside the tick, which must not wait on a plugin process.
        _hookOptions = new WireOptions();
        // A plugin that stops reading its connection cannot hold a delivery forever: each push has a deadline, and the
        // framework also caps how many deliveries one subscription may have in flight. The deadline is PushAsync's
        // own (it has to tell its timeout from the caller's cancellation to count it), so the framework's is off.
        _subscriptionOptions = new WireOptions { LocalPush = push, LocalPushTimeout = Timeout.InfiniteTimeSpan, IndexRegistry = index };
    }

    /// <summary>How many times this plugin left a pushed event unanswered past the deadline (at most one per cool-down).</summary>
    public int PushTimeouts => Volatile.Read(ref _pushTimeouts);

    // DotBoxD delivers one event to every plugin's handlers in turn, so the time one plugin takes to accept a push
    // is time the next plugin waits for the same event. A plugin that lets a push time out is therefore not asked
    // again for a while (its events are dropped, which only hurts itself), and each such incident is counted so the
    // supervisor can stop a plugin that keeps doing it.
    internal async ValueTask PushAsync(string subscriptionId, ReadOnlyMemory<byte> projectedValue, CancellationToken ct)
    {
        if (Environment.TickCount64 < Volatile.Read(ref _pushesRefusedUntil))
        {
            throw new TimeoutException("The plugin is not accepting pushed events; this one was dropped.");
        }

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(_pushTimeout);
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        try
        {
            await _callback!.OnEventAsync(subscriptionId, projectedValue, deadline.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException exception) when (!ct.IsCancellationRequested)
        {
            // Pushes already in flight time out together; they are one incident.
            var now = Environment.TickCount64;
            var until = Volatile.Read(ref _pushesRefusedUntil);
            if (now >= until && Interlocked.CompareExchange(ref _pushesRefusedUntil, now + (long)PushCoolDown.TotalMilliseconds, until) == until)
            {
                Interlocked.Increment(ref _pushTimeouts);
            }

            throw new TimeoutException(
                $"The plugin did not accept the push for subscription '{subscriptionId}' within {_pushTimeout.TotalSeconds:0.###} s.", exception);
        }
        finally
        {
            ChargeWait(started, System.Diagnostics.Stopwatch.GetTimestamp());
        }
    }

    // The time a plugin takes to answer is time the event's next recipients wait. It is charged to the plugin like
    // any other host time, so one that answers slowly but inside the deadline is stopped by the cost guard instead
    // of holding everyone else's events back indefinitely. Pushes overlap, so what is charged is the time during
    // which at least one was outstanding, not their sum: a short stall under many events is a short charge.
    private void ChargeWait(long started, long ended)
    {
        long charge;
        lock (_chargeGate)
        {
            var from = Math.Max(started, _chargedUntil);
            charge = Math.Max(0, ended - from);
            _chargedUntil = Math.Max(_chargedUntil, ended);
        }

        if (charge > 0)
        {
            _waited?.Invoke(charge);
        }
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
