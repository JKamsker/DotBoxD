using DotArena.Engine.Rules;

namespace DotArena.Engine.Simulation;

/// <summary>
/// Deterministic perk composition. Each equipped perk is asked separately, in ordinal perk-id order; deltas are
/// summed (order-independent) and only the composed value is clamped to the configured bounds. A perk that is
/// not available (uninstalled, revoked, its plugin disconnected) contributes nothing, and any exception from a
/// perk evaluator is converted into a zero delta plus a <see cref="PerkFault"/> event.
/// </summary>
internal sealed class PerkSystem(WorldState world, IPerkRules rules)
{
    public async ValueTask RefreshStatsAsync(List<ArenaEvent> events, CancellationToken cancellationToken)
    {
        var refreshTicks = Math.Max(1, world.Config.Ticks(world.Config.StatRefreshMs));
        // Start one dot further every tick: when a budget runs out, a different dot is the first to wait each time.
        var count = world.Dots.Count;
        for (var i = 0; i < count; i++)
        {
            var dot = world.Dots[(world.Tick % count + count + i) % count];
            if (!dot.Alive || (!dot.StatsDirty && (world.Tick - dot.SpawnTick) % refreshTicks != 0))
            {
                continue;
            }

            if (OutOfBudget(dot))
            {
                // Over budget: keep the current modifiers and retry on the next tick.
                dot.StatsDirty = true;
                continue;
            }

            dot.Stationary = Math.Abs(dot.X - dot.RefreshAnchorX) < 1 && Math.Abs(dot.Y - dot.RefreshAnchorY) < 1;
            dot.RefreshAnchorX = dot.X;
            dot.RefreshAnchorY = dot.Y;
            dot.StatsDirty = false;
            var composed = await ComposeStatsAsync(dot, events, cancellationToken).ConfigureAwait(false);
            if (OutOfBudget(dot))
            {
                // A budget ran out during this evaluation, so part of it may have been cut short and answered "no
                // effect". Keep what the dot had and evaluate it again on the next tick.
                dot.StatsDirty = true;
                continue;
            }

            dot.Modifiers = composed;
        }
    }

    public async ValueTask<StatDelta> ComposeStatsAsync(Dot dot, List<ArenaEvent> events, CancellationToken cancellationToken)
    {
        var total = StatDelta.Zero;
        foreach (var perk in Ordered(dot.Loadout))
        {
            if (!rules.IsAvailable(perk))
            {
                continue;
            }

            var query = new StatQuery(
                perk,
                dot.Id,
                world.Tick - dot.SpawnTick,
                Math.Min(world.Tick - dot.LastCombatTick, 1_000_000),
                dot.Stationary);
            try
            {
                total = total.Add(await rules.EvaluateStatsAsync(query, cancellationToken).ConfigureAwait(false));
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                events.Add(new PerkFault(perk, ex.Message));
            }
        }

        return total;
    }

    /// <summary>Composes the final combat rates from both combatants' loadouts, after the outcome is known.</summary>
    public async ValueTask<CombatRates> ComposeCombatAsync(
        Dot attacker,
        Dot defender,
        bool attackerWon,
        List<ArenaEvent> events,
        CancellationToken cancellationToken)
    {
        var delta = await SumAsync(attacker, isAttacker: true, attackerWon, events, cancellationToken).ConfigureAwait(false);
        delta = delta.Add(await SumAsync(defender, isAttacker: false, attackerWon, events, cancellationToken).ConfigureAwait(false));
        var config = world.Config;
        return new CombatRates(
            config.KillRewardBounds.Clamp(config.KillRewardPercent + delta.KillRewardPoints),
            config.PenaltyBounds.Clamp(config.FailPenaltyPercent + delta.AttackerPenaltyPoints),
            config.DefenderDamageBounds.Clamp(config.DefenderDamagePercent + delta.DefenderDamagePoints));
    }

    public bool IsAvailable(string perkId) => rules.IsAvailable(perkId);

    public void BeginTick() => rules.BeginTick();

    private async ValueTask<CombatDelta> SumAsync(
        Dot dot,
        bool isAttacker,
        bool attackerWon,
        List<ArenaEvent> events,
        CancellationToken cancellationToken)
    {
        var total = CombatDelta.Zero;
        foreach (var perk in Ordered(dot.Loadout))
        {
            if (!rules.IsAvailable(perk) || !rules.HasBudget(perk))
            {
                continue;
            }

            try
            {
                var query = new CombatQuery(perk, isAttacker, attackerWon);
                total = total.Add(await rules.EvaluateCombatAsync(query, cancellationToken).ConfigureAwait(false));
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                events.Add(new PerkFault(perk, ex.Message));
            }
        }

        return total;
    }

    private bool OutOfBudget(Dot dot)
    {
        foreach (var perk in dot.Loadout)
        {
            if (rules.IsAvailable(perk) && !rules.HasBudget(perk))
            {
                return true;
            }
        }

        return false;
    }

    private static string[] Ordered(string[] loadout)
    {
        if (loadout.Length < 2)
        {
            return loadout;
        }

        var copy = (string[])loadout.Clone();
        Array.Sort(copy, StringComparer.Ordinal);
        return copy;
    }
}
