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
    /// Authorizes like <see cref="Require"/> and runs <paramref name="work"/>. For direct RPC calls the host time it
    /// takes is charged to the calling plugin, so the cost guard sees cheap-but-frequent world calls, not only
    /// sandbox time. Sandbox bindings are not charged here: their time is already part of the kernel's run.
    /// </summary>
    public T Metered<T>(string capability, string operation, Func<PluginGrants, T> work)
    {
        var grants = Require(capability, operation);
        if (!countRpc)
        {
            return work(grants);
        }

        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        try
        {
            return work(grants);
        }
        finally
        {
            Interlocked.Add(ref Services.Metrics.For(grants.PluginName).HostCallTicks, System.Diagnostics.Stopwatch.GetTimestamp() - started);
        }
    }

    public void Deny(string capability, string operation)
    {
        var plugin = caller()?.PluginName ?? "(no caller)";
        var path = countRpc ? "RPC" : "sandbox binding";
        Services.Metrics.Deny(plugin, operation, $"{path} denied: capability '{capability}' not granted");
    }

    public static DotPublicState Public(ArenaSnapshot snapshot, string id)
        => snapshot.TryGet(id, out var dot) ? Public(dot) : new DotPublicState(id, 0, 0, false, false, false, false);

    public static DotPublicState Public(DotState dot)
        => new(dot.Id, dot.X, dot.Y, dot.Alive, dot.CoolingDown, dot.RecentlyFought, dot.JustSpawned);

    public static BotSelf Self(ArenaSnapshot snapshot, string id)
        => snapshot.TryGet(id, out var dot)
            ? new BotSelf(dot.Id, dot.X, dot.Y, dot.Power, dot.Alive, dot.Alive && !dot.CoolingDown, dot.AttackRange)
            : new BotSelf(id, 0, 0, 0, false, false, 0);
}
