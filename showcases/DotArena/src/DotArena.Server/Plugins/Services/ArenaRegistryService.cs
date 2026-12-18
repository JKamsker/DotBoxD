using DotArena.Contracts.Ipc;
using DotArena.Server.Plugins.Hosting;
using DotArena.Server.Plugins.State;

namespace DotArena.Server.Plugins.Services;

/// <summary>
/// DotArena registration and reporting for ONE plugin identity. Offers are requests: approval, spawning and
/// ownership stay host decisions. All inputs are bounded before they touch host state, and the calls that change
/// shared state or scan the world are rate-limited per plugin. Every call that adds host state runs under one
/// lock that <see cref="Close"/> also takes, so once the supervisor has closed a session no call still running on
/// its connection can put back what the cleanup removes.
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
    private readonly Operator.RateBudget _reports = new(SensingReportsPerSecond);
    private readonly object _serving = new();
    private bool _closed;

    /// <summary>Live sensing reports kept per second; the rest are dropped without an error.</summary>
    public const int SensingReportsPerSecond = 60;

    /// <summary>Ends this session's registrations. Returns after every call already adding state has finished.</summary>
    public void Close()
    {
        lock (_serving)
        {
            _closed = true;
        }
    }

    public ValueTask<int> OfferPerksAsync(PerkDescriptor[] perks, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(perks);
        Count("Registry.OfferPerksAsync");
        // A perk reaches every player's perk list and runs hooks inside the tick: only configured perk providers may offer.
        Require(ArenaCapabilities.PerkOffer, "offer perks");
        Throttle(_offers, "offer perks");
        var approved = Serve(() => services.Perks.Offer(_pluginName, perks));
        services.Metrics.Lifecycle.Add($"{_pluginName}: offered {perks.Length} perks, {approved} approved");
        return ValueTask.FromResult(approved);
    }

    public async ValueTask<bool> OfferUiPanelAsync(string perkId, string packageJson, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(perkId);
        ArgumentNullException.ThrowIfNull(packageJson);
        Count("Registry.OfferUiPanelAsync");
        Require(ArenaCapabilities.PerkOffer, "offer UI panel");
        Throttle(_offers, "offer UI panel");
        if (panels.IsCurrent(_pluginName, perkId, packageJson))
        {
            return true;
        }

        // Importing and trial-installing a package is host work done for this plugin: it is charged to it.
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        string? error;
        try
        {
            var package = panels.Import(_pluginName, perkId, packageJson, out error);
            error ??= await Components.ViewerPanelSession.ProbeAsync(package!, ct).ConfigureAwait(false);
            if (error is null)
            {
                Serve(() => panels.Store(_pluginName, perkId, packageJson, package!, out error));
            }
        }
        finally
        {
            Interlocked.Add(ref services.Metrics.For(_pluginName).HostCallTicks, System.Diagnostics.Stopwatch.GetTimestamp() - started);
        }

        if (error is not null)
        {
            services.Metrics.Deny(_pluginName, "offer UI panel", error);
            return false;
        }

        services.Metrics.Lifecycle.Add($"{_pluginName}: UI panel for '{perkId}' validated and accepted");
        return true;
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
        Require(ArenaCapabilities.BotIntent, "offer bot behaviors");

        Throttle(_offers, "offer bot behaviors");
        var accepted = Serve(() => services.Bots.RegisterBehaviors(_pluginName, behaviors));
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
        // The operator reads these as the bot plugin's numbers, so only a plugin that drives bots may report them.
        Require(ArenaCapabilities.BotIntent, "report sensing");
        // Only the three known modes are kept, so a plugin cannot grow the host's table with made-up keys, and only
        // numbers the operator page can show (see SensingReports).
        if (SensingReports.Sane(report) is { } sane && _reports.TryTake())
        {
            Serve(() => services.Metrics.LiveSensing[sane.Mode] = (sane, DateTimeOffset.Now));
        }

        return ValueTask.CompletedTask;
    }

    public ValueTask CompleteComparisonAsync(int comparisonId, SensingReport[] results, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(results);
        Count("Registry.CompleteComparisonAsync");
        Require(ArenaCapabilities.BotIntent, "complete comparison");
        Throttle(_offers, "complete comparison");
        var reports = results.Take(8).Select(SensingReports.Sane).OfType<SensingReport>().ToArray();
        Serve(() =>
        {
            services.Bots.CompleteComparison(_pluginName, comparisonId, reports);
            return true;
        });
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

    private T Serve<T>(Func<T> change)
    {
        lock (_serving)
        {
            return _closed ? throw new InvalidOperationException("The plugin session has ended.") : change();
        }
    }

    private void Require(string capability, string operation)
    {
        if (!grants.Allows(capability))
        {
            services.Metrics.Deny(_pluginName, operation, $"capability '{capability}' not granted");
            throw new UnauthorizedAccessException($"capability '{capability}' is not granted for {operation}.");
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
