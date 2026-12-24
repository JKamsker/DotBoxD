using DotBoxD.Services.Attributes;

namespace DotArena.Contracts.Ipc;

/// <summary>
/// Plugin -&gt; host registration and reporting. Offers are requests, not grants: perks still need operator
/// approval, bots are spawned by the host, and every id-taking call is checked against what this plugin's
/// session owns. The host provides it on the plugin's control connection, so it is bound to that plugin session;
/// a plugin reaches it with <c>server.Connection.Get&lt;IArenaPluginRegistry&gt;()</c>.
/// </summary>
[RpcService]
public interface IArenaPluginRegistry
{
    /// <summary>Offers perks this plugin implements. Returns how many the host's approval policy accepted.</summary>
    ValueTask<int> OfferPerksAsync(PerkDescriptor[] perks, CancellationToken ct = default);

    /// <summary>Offers a sandboxed UI panel (a data-only <c>UiPackage</c> JSON) shown to holders of its perk.</summary>
    ValueTask<bool> OfferUiPanelAsync(string perkId, string packageJson, CancellationToken ct = default);

    /// <summary>Ids of living dots that currently have <paramref name="perkId"/> equipped (own perks only).</summary>
    ValueTask<string[]> GetPerkHoldersAsync(string perkId, CancellationToken ct = default);

    /// <summary>Declares bot behaviors this plugin drives; the host spawns bots for them per operator config.</summary>
    ValueTask<int> OfferBotBehaviorsAsync(string[] behaviors, CancellationToken ct = default);

    /// <summary>The bots currently assigned to this plugin session.</summary>
    ValueTask<BotAssignment[]> GetBotAssignmentsAsync(CancellationToken ct = default);

    /// <summary>The operator's current sensing mode and any pending comparison request.</summary>
    ValueTask<BotDirective> GetBotDirectiveAsync(CancellationToken ct = default);

    /// <summary>Live per-bot-tick sensing measurements (worker-side timings).</summary>
    ValueTask ReportSensingAsync(SensingReport report, CancellationToken ct = default);

    /// <summary>Completes a comparison the operator requested; the host resumes the paused simulation.</summary>
    ValueTask CompleteComparisonAsync(int comparisonId, SensingReport[] results, CancellationToken ct = default);

    /// <summary>A short, bounded line for the operator's plugin log.</summary>
    ValueTask ReportLogAsync(string message, CancellationToken ct = default);
}
