using System.Diagnostics;
using DotArena.Contracts.Hooks;
using DotArena.Engine.Rules;
using DotArena.Server.Operator;
using DotArena.Server.Plugins.State;
using DotBoxD.Plugins;
using DotBoxD.Plugins.Kernel;
using DotBoxD.Plugins.Runtime;

namespace DotArena.Server.Plugins.Hosting;

/// <summary>
/// Adapts the engine's <see cref="IPerkRules"/> seam onto DotBoxD result hooks. Each call fires one hook for one
/// (dot, perk) pair; the matching plugin rule runs in-process as verified, fuel-metered IR. The answer is then
/// bounded per perk (±<see cref="MaxPerPerkPoints"/>) before the engine composes and clamps the loadout total.
/// Unavailable perks, abstentions and faults all mean "no effect".
/// Plugin hooks run inside the tick, so the time they may take per tick is budgeted, and the budget is split
/// between the plugins that provide active perks: a plugin whose hooks are slow uses up its own share and loses its
/// own perks for the rest of that tick, while every other plugin's perks keep working.
/// </summary>
public sealed class PerkHookRules(PerkCatalog catalog, ArenaMetrics metrics, TimeSpan? tickBudget = null) : IPerkRules
{
    public const int MaxPerPerkPoints = 100;

    private readonly long _tickBudget = (long)((tickBudget ?? TimeSpan.FromMilliseconds(10)).TotalSeconds * Stopwatch.Frequency);
    // Only the tick touches these: time each plugin's hooks have used in the current tick, and each plugin's share.
    private readonly Dictionary<string, long> _spentThisTick = new(StringComparer.Ordinal);
    private long _ownerBudget;
    private PluginServer? _server;
    private KernelOwners? _owners;

    /// <summary>Connects the rules to the plugin server (the server is built after the world it serves).</summary>
    public void Attach(PluginServer server, KernelOwners owners)
    {
        _owners = owners;
        _server = server;
    }

    public bool IsAvailable(string perkId) => _server is not null && catalog.IsActive(perkId);

    public void BeginTick()
    {
        _spentThisTick.Clear();
        _ownerBudget = _tickBudget / Math.Max(1, catalog.ActiveOwners());
    }

    public bool HasBudget(string perkId)
    {
        if (catalog.OwnerOf(perkId) is not { } owner || _spentThisTick.GetValueOrDefault(owner) < _ownerBudget)
        {
            return true;
        }

        Interlocked.Increment(ref metrics.PerkBudgetDeferrals);
        return false;
    }

    public async ValueTask<StatDelta> EvaluateStatsAsync(StatQuery query, CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        Interlocked.Increment(ref metrics.PerkStatCalls);
        var owner = catalog.OwnerOf(query.PerkId);
        var context = new PerkStatsContext(query.PerkId, query.DotId, query.TicksAlive, query.TicksSinceCombat, query.Stationary);
        try
        {
            var options = new ResultHookDispatchOptions<PerkStatsResult> { KernelFilter = OwnedBy(owner, started) };
            var result = await _server!.Hooks.FireAsync<PerkStatsContext, PerkStatsResult>(context, options, cancellationToken)
                .ConfigureAwait(false);
            return result is { Success: true } r
                ? new StatDelta(Bound(r.SpeedPercent), Bound(r.GrowthPercent), Bound(r.CooldownPercent), Bound(r.RangePercent))
                : StatDelta.Zero;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return Fault(query.PerkId, owner, ex, StatDelta.Zero);
        }
        finally
        {
            Spend(owner, started);
        }
    }

    public async ValueTask<CombatDelta> EvaluateCombatAsync(CombatQuery query, CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        Interlocked.Increment(ref metrics.PerkCombatCalls);
        var owner = catalog.OwnerOf(query.PerkId);
        var context = new PerkCombatContext(query.PerkId, query.IsAttacker, query.AttackerWon);
        try
        {
            var options = new ResultHookDispatchOptions<PerkCombatResult> { KernelFilter = OwnedBy(owner, started) };
            var result = await _server!.Hooks.FireAsync<PerkCombatContext, PerkCombatResult>(context, options, cancellationToken)
                .ConfigureAwait(false);
            return result is { Success: true } r
                ? new CombatDelta(Bound(r.AttackerPenaltyPoints), Bound(r.DefenderDamagePoints), Bound(r.KillRewardPoints))
                : CombatDelta.Zero;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return Fault(query.PerkId, owner, ex, CombatDelta.Zero);
        }
        finally
        {
            Spend(owner, started);
        }
    }

    // Only the plugin that owns a perk may answer for it. Without this, any plugin's hook with a higher priority would
    // answer for every perk, including other plugins'. One evaluation walks every hook that plugin installed until one
    // answers, so the walk also stops as soon as the plugin's share of the tick is used up: the budget bounds the time
    // inside one evaluation, not only the number of evaluations.
    private Func<InstalledKernel, bool> OwnedBy(string? owner, long started)
    {
        var spentBefore = owner is null ? 0 : _spentThisTick.GetValueOrDefault(owner);
        return kernel => owner is not null &&
            string.Equals(_owners!.NameOf(kernel), owner, StringComparison.Ordinal) &&
            spentBefore + (Stopwatch.GetTimestamp() - started) < _ownerBudget;
    }

    private void Spend(string? owner, long started)
    {
        var elapsed = Stopwatch.GetTimestamp() - started;
        Interlocked.Add(ref metrics.PerkHookTicks, elapsed);
        if (owner is not null)
        {
            _spentThisTick[owner] = _spentThisTick.GetValueOrDefault(owner) + elapsed;
        }
    }

    /// <summary>Per-perk sanity bound applied before composition: an absurd answer cannot dominate a loadout.</summary>
    public static int Bound(int points) => Math.Clamp(points, -MaxPerPerkPoints, MaxPerPerkPoints);

    private T Fault<T>(string perkId, string? owner, Exception ex, T fallback)
    {
        Interlocked.Increment(ref metrics.PerkFaults);
        metrics.Fault((owner ?? "host") + " perk " + perkId, ex.Message);
        return fallback;
    }
}
