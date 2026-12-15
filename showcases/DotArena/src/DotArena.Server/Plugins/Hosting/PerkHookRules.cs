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
/// </summary>
public sealed class PerkHookRules(PerkCatalog catalog, ArenaMetrics metrics, TimeSpan? tickBudget = null) : IPerkRules
{
    public const int MaxPerPerkPoints = 100;

    // Plugin hooks run inside the tick. Once they have used this much time in one tick, the engine defers the rest
    // (see IPerkRules.HasBudget), so a slow or hostile perk plugin degrades perks instead of freezing the game.
    private readonly long _tickBudget = (long)((tickBudget ?? TimeSpan.FromMilliseconds(10)).TotalSeconds * Stopwatch.Frequency);
    private long _spentThisTick;
    private PluginServer? _server;
    private KernelOwners? _owners;

    /// <summary>Connects the rules to the plugin server (the server is built after the world it serves).</summary>
    public void Attach(PluginServer server, KernelOwners owners)
    {
        _owners = owners;
        _server = server;
    }

    public bool IsAvailable(string perkId) => _server is not null && catalog.IsActive(perkId);

    public void BeginTick() => Volatile.Write(ref _spentThisTick, 0);

    public bool HasBudget
    {
        get
        {
            if (Volatile.Read(ref _spentThisTick) < _tickBudget)
            {
                return true;
            }

            Interlocked.Increment(ref metrics.PerkBudgetDeferrals);
            return false;
        }
    }

    public async ValueTask<StatDelta> EvaluateStatsAsync(StatQuery query, CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        Interlocked.Increment(ref metrics.PerkStatCalls);
        var context = new PerkStatsContext(query.PerkId, query.DotId, query.TicksAlive, query.TicksSinceCombat, query.Stationary);
        try
        {
            var options = new ResultHookDispatchOptions<PerkStatsResult> { KernelFilter = OwnedBy(query.PerkId) };
            var result = await _server!.Hooks.FireAsync<PerkStatsContext, PerkStatsResult>(context, options, cancellationToken)
                .ConfigureAwait(false);
            return result is { Success: true } r
                ? new StatDelta(Bound(r.SpeedPercent), Bound(r.GrowthPercent), Bound(r.CooldownPercent), Bound(r.RangePercent))
                : StatDelta.Zero;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return Fault(query.PerkId, ex, StatDelta.Zero);
        }
        finally
        {
            Spend(started);
        }
    }

    public async ValueTask<CombatDelta> EvaluateCombatAsync(CombatQuery query, CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        Interlocked.Increment(ref metrics.PerkCombatCalls);
        var context = new PerkCombatContext(query.PerkId, query.IsAttacker, query.AttackerWon);
        try
        {
            var options = new ResultHookDispatchOptions<PerkCombatResult> { KernelFilter = OwnedBy(query.PerkId) };
            var result = await _server!.Hooks.FireAsync<PerkCombatContext, PerkCombatResult>(context, options, cancellationToken)
                .ConfigureAwait(false);
            return result is { Success: true } r
                ? new CombatDelta(Bound(r.AttackerPenaltyPoints), Bound(r.DefenderDamagePoints), Bound(r.KillRewardPoints))
                : CombatDelta.Zero;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return Fault(query.PerkId, ex, CombatDelta.Zero);
        }
        finally
        {
            Spend(started);
        }
    }

    // Only the plugin that owns a perk may answer for it. Without this, any plugin's hook with a higher priority would
    // answer for every perk, including other plugins'.
    private Func<InstalledKernel, bool> OwnedBy(string perkId)
        => kernel => _owners!.NameOf(kernel) is { } plugin && catalog.IsOwnedBy(perkId, plugin);

    private void Spend(long started)
    {
        var elapsed = Stopwatch.GetTimestamp() - started;
        Interlocked.Add(ref _spentThisTick, elapsed);
        Interlocked.Add(ref metrics.PerkHookTicks, elapsed);
    }

    /// <summary>Per-perk sanity bound applied before composition: an absurd answer cannot dominate a loadout.</summary>
    public static int Bound(int points) => Math.Clamp(points, -MaxPerPerkPoints, MaxPerPerkPoints);

    private T Fault<T>(string perkId, Exception ex, T fallback)
    {
        Interlocked.Increment(ref metrics.PerkFaults);
        metrics.Fault((catalog.OwnerOf(perkId) ?? "host") + " perk " + perkId, ex.Message);
        return fallback;
    }
}
