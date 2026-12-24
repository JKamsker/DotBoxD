using System.Diagnostics;
using DotArena.Server.Operator;
using DotArena.Server.Plugins.Hosting;

namespace DotArena.Server.Plugins.Services;

/// <summary>
/// The single place where world-surface calls are authorized and projected. A call without a caller (no plugin
/// on whose behalf it runs) or without the capability is counted as a denial and rejected.
/// </summary>
internal sealed class ArenaGatekeeper(ArenaServices services, Func<PluginGrants?> caller, bool countRpc)
{
    public ArenaServices Services { get; } = services;

    public ArenaSnapshot Snapshot => Services.World.Snapshot;

    public PluginGrants Require(string capability, string operation)
    {
        var grants = caller();
        if (grants is null || !grants.Allows(capability))
        {
            Deny(capability, operation);
            throw new UnauthorizedAccessException($"capability '{capability}' is not granted for {operation}.");
        }

        if (countRpc)
        {
            Services.Metrics.For(grants.PluginName).Rpc(operation);
        }

        return grants;
    }

    /// <summary>
    /// Authorizes like <see cref="Require"/> and returns a scope around the call's work. For direct RPC calls the host
    /// time until the scope is disposed is charged to the calling plugin, so the cost guard sees cheap-but-frequent
    /// world calls, not only sandbox time. Sandbox bindings are not charged here: their time is already part of the
    /// kernel's run.
    /// </summary>
    public MeteredCall Metered(string capability, string operation)
    {
        var grants = Require(capability, operation);
        return countRpc
            ? new MeteredCall(grants, Services.Metrics.For(grants.PluginName), Stopwatch.GetTimestamp())
            : new MeteredCall(grants, null, 0);
    }

    public void Deny(string capability, string operation)
    {
        var plugin = caller()?.PluginName ?? "(no caller)";
        var path = countRpc ? "RPC" : "sandbox binding";
        Services.Metrics.Deny(plugin, operation, $"{path} denied: capability '{capability}' not granted");
    }

    public static DotPublicState Public(ArenaSnapshot snapshot, string id)
        => snapshot.TryRead(id, Public, out var state) ? state : new DotPublicState(id, 0, 0, false, false, false, false);

    public static DotPublicState Public(in DotState dot)
        => new(dot.Id, dot.X, dot.Y, dot.Alive, dot.CoolingDown, dot.RecentlyFought, dot.JustSpawned);

    public static BotSelf Self(ArenaSnapshot snapshot, string id)
        => snapshot.TryRead(id, Self, out var self) ? self : new BotSelf(id, 0, 0, 0, false, false, 0);

    private static BotSelf Self(in DotState dot)
        => new(dot.Id, dot.X, dot.Y, dot.Power, dot.Alive, dot.Alive && !dot.CoolingDown, dot.AttackRange);
}

/// <summary>One authorized world call: who made it, and (for direct RPC) the host time to charge on dispose.</summary>
internal readonly struct MeteredCall(PluginGrants caller, PluginCounters? charge, long started) : IDisposable
{
    public PluginGrants Caller { get; } = caller;

    public void Dispose()
    {
        if (charge is not null)
        {
            Interlocked.Add(ref charge.HostCallTicks, Stopwatch.GetTimestamp() - started);
        }
    }
}
