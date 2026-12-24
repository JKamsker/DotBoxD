using DotArena.Engine.Rules;

namespace DotArena.Engine.Simulation;

/// <summary>
/// Resolves the tick's attack requests one at a time, in arrival order, against the current authoritative
/// state. Each accepted attack is atomic: validation, outcome selection, perk rate composition and the power
/// updates of both combatants happen before the next request is looked at. Rejected requests change nothing
/// (no cooldown, no power, no combat timer).
/// </summary>
internal sealed class CombatSystem(WorldState world, PerkSystem perks)
{
    public async ValueTask ResolveAsync(
        IReadOnlyList<AttackCommand> attacks,
        List<ArenaEvent> events,
        CancellationToken cancellationToken)
    {
        foreach (var attack in attacks)
        {
            var rejection = Validate(attack, out var attacker, out var defender);
            if (rejection is { } reason)
            {
                events.Add(new AttackRejected(attack.ActorId, attack.TargetId, reason));
                continue;
            }

            await ApplyAsync(attacker!, defender!, events, cancellationToken).ConfigureAwait(false);
        }
    }

    private AttackRejection? Validate(AttackCommand attack, out Dot? attacker, out Dot? defender)
    {
        attacker = world.Find(attack.ActorId);
        defender = null;
        if (attacker is null)
        {
            return AttackRejection.UnknownActor;
        }

        // Duplicate detection runs before every other check so a replayed request can never become valid later.
        if (attack.Sequence <= attacker.LastAttackSequence)
        {
            return AttackRejection.Duplicate;
        }

        attacker.LastAttackSequence = attack.Sequence;
        if (!attacker.Alive)
        {
            return AttackRejection.ActorDead;
        }

        if (string.Equals(attack.ActorId, attack.TargetId, StringComparison.Ordinal))
        {
            return AttackRejection.SelfTarget;
        }

        defender = world.Find(attack.TargetId);
        if (defender is null)
        {
            return AttackRejection.UnknownTarget;
        }

        if (!defender.Alive)
        {
            return AttackRejection.TargetDead;
        }

        if (attacker.CoolingDown(world.Tick))
        {
            return AttackRejection.CoolingDown;
        }

        var range = (long)world.EffectiveRange(attacker);
        var dx = attacker.X - defender.X;
        var dy = attacker.Y - defender.Y;
        return (dx * dx) + (dy * dy) > range * range ? AttackRejection.OutOfRange : null;
    }

    private async ValueTask ApplyAsync(Dot attacker, Dot defender, List<ArenaEvent> events, CancellationToken cancellationToken)
    {
        // Outcome selection uses raw pre-attack power; perks only adjust the result rates afterwards.
        var a = attacker.Power;
        var d = defender.Power;
        var attackerWon = a > d;
        var rates = await perks.ComposeCombatAsync(attacker, defender, attackerWon, events, cancellationToken)
            .ConfigureAwait(false);
        var outcome = CombatRules.Resolve(a, d, rates, world.Config.MaxPower);

        attacker.Power = outcome.AttackerPower;
        attacker.CooldownUntilTick = world.Tick + world.EffectiveCooldownTicks(attacker);
        attacker.LastCombatTick = world.Tick;
        defender.LastCombatTick = world.Tick;
        if (outcome.DefenderKilled)
        {
            defender.Power = 0;
            defender.Alive = false;
            defender.DirX = 0;
            defender.DirY = 0;
            defender.Modifiers = default;
            defender.RespawnAtTick = world.Tick + world.Config.Ticks(world.Config.RespawnDelayMs);
        }
        else
        {
            defender.Power = outcome.DefenderPower;
        }

        events.Add(new CombatResolved(
            attacker.Id,
            defender.Id,
            outcome.AttackerWon,
            outcome.DefenderKilled,
            (int)defender.X,
            (int)defender.Y));
    }
}
