using DotArena.Contracts.Ipc;
using DotArena.Server.Plugins.Hosting;
using DotArena.Server.Plugins.State;

namespace DotArena.Server.Plugins.Services;

/// <summary>
/// DotArena registration and reporting for ONE plugin identity. Offers are requests: approval, spawning and
/// ownership stay host decisions. All inputs are bounded before they touch host state, and the calls that change
/// shared state or scan the world are rate-limited per plugin.
/// </summary>
internal sealed class ArenaRegistryService(PluginGrants grants, ArenaServices services, UiPanelRegistry panels)
    : IArenaPluginRegistry
{
    /// <summary>Offers (perks, UI panels, bot behaviors) per second. Each one can reach every connected viewer.</summary>
    public const int OffersPerSecond = 2;

    /// <summary>World-scanning queries (perk holders, bot assignments) per second.</summary>
    public const int ScansPerSecond = 10;

    private readonly string _pluginName = grants.PluginName;
    private readonly Operator.RateBudget _logBudget = new(10);
    private readonly Operator.RateBudget _offers = new(OffersPerSecond);
    private readonly Operator.RateBudget _scans = new(ScansPerSecond);

    public ValueTask<int> OfferPerksAsync(PerkDescriptor[] perks, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(perks);
        Count("Registry.OfferPerksAsync");
        Throttle(_offers, "offer perks");
        var approved = services.Perks.Offer(_pluginName, perks);
        services.Metrics.Lifecycle.Add($"{_pluginName}: offered {perks.Length} perks, {approved} approved");
        return ValueTask.FromResult(approved);
    }

    public ValueTask<bool> OfferUiPanelAsync(string perkId, string packageJson, CancellationToken ct = default)
    {
        Count("Registry.OfferUiPanelAsync");
        Throttle(_offers, "offer UI panel");
        if (!panels.Offer(_pluginName, perkId, packageJson, out var error))
        {
            services.Metrics.Deny(_pluginName, "offer UI panel", error ?? "rejected");
            return ValueTask.FromResult(false);
        }

        services.Metrics.Lifecycle.Add($"{_pluginName}: UI panel for '{perkId}' validated and accepted");
        return ValueTask.FromResult(true);
    }

    public ValueTask<string[]> GetPerkHoldersAsync(string perkId, CancellationToken ct = default)
    {
        Count("Registry.GetPerkHoldersAsync");
        Throttle(_scans, "get perk holders");
        if (!services.Perks.IsOwnedBy(perkId, _pluginName))
        {
            return ValueTask.FromResult(Array.Empty<string>());
        }

        var holders = services.World.Snapshot.Dots
            .Where(d => d.Alive && d.Loadout.Contains(perkId, StringComparer.Ordinal))
            .Select(d => d.Id)
            .Take(256)
            .ToArray();
        return ValueTask.FromResult(holders);
    }

    public ValueTask<int> OfferBotBehaviorsAsync(string[] behaviors, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(behaviors);
        Count("Registry.OfferBotBehaviorsAsync");
        // Owning a behavior makes the host spawn bots for this plugin, so it needs the bot capability.
        RequireBotIntent("offer bot behaviors");

        Throttle(_offers, "offer bot behaviors");
        var accepted = services.Bots.RegisterBehaviors(_pluginName, behaviors);
        services.Metrics.Lifecycle.Add($"{_pluginName}: registered {accepted} bot behaviors");
        return ValueTask.FromResult(accepted);
    }

    public ValueTask<BotAssignment[]> GetBotAssignmentsAsync(CancellationToken ct = default)
    {
        Count("Registry.GetBotAssignmentsAsync");
        Throttle(_scans, "get bot assignments");
        return ValueTask.FromResult(services.Bots.Assignments(_pluginName));
    }

    public ValueTask<BotDirective> GetBotDirectiveAsync(CancellationToken ct = default)
    {
        Count("Registry.GetBotDirectiveAsync");
        return ValueTask.FromResult(services.Bots.Directive());
    }

    public ValueTask ReportSensingAsync(SensingReport report, CancellationToken ct = default)
    {
        Count("Registry.ReportSensingAsync");
        // Only the three known modes are kept, so a plugin cannot grow the host's table with made-up keys.
        if (report is { Mode: >= SensingModes.PerEntityRpc and <= SensingModes.Pushdown })
        {
            services.Metrics.LiveSensing[report.Mode] = (report, DateTimeOffset.Now);
        }

        return ValueTask.CompletedTask;
    }

    public ValueTask CompleteComparisonAsync(int comparisonId, SensingReport[] results, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(results);
        Count("Registry.CompleteComparisonAsync");
        RequireBotIntent("complete comparison");
        Throttle(_offers, "complete comparison");
        services.Bots.CompleteComparison(_pluginName, comparisonId, results);
        return ValueTask.CompletedTask;
    }

    public ValueTask ReportLogAsync(string message, CancellationToken ct = default)
    {
        Count("Registry.ReportLogAsync");
        if (!_logBudget.TryTake())
        {
            return ValueTask.CompletedTask;
        }

        services.Metrics.PluginLog.Add(_pluginName + ": " + Operator.ArenaMetrics.Trim(message ?? string.Empty));
        return ValueTask.CompletedTask;
    }

    private void Count(string operation) => services.Metrics.For(_pluginName).Rpc(operation);

    private void RequireBotIntent(string operation)
    {
        if (!grants.Allows(ArenaCapabilities.BotIntent))
        {
            services.Metrics.Deny(_pluginName, operation, $"capability '{ArenaCapabilities.BotIntent}' not granted");
            throw new UnauthorizedAccessException($"capability '{ArenaCapabilities.BotIntent}' is not granted for {operation}.");
        }
    }

    private void Throttle(Operator.RateBudget budget, string operation)
    {
        if (!budget.TryTake())
        {
            services.Metrics.Deny(_pluginName, operation, "rate limit exceeded");
            throw new InvalidOperationException($"Rate limit exceeded for {operation}.");
        }
    }
}
