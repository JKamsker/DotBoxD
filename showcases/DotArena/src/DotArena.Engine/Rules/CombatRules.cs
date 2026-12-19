namespace DotArena.Engine.Rules;

/// <summary>The final (already composed and clamped) rates one combat resolves with.</summary>
public readonly record struct CombatRates(int KillRewardPercent, int FailPenaltyPercent, int DefenderDamagePercent);

/// <summary>Post-combat powers. <see cref="DefenderKilled"/> implies the defender's power is 0.</summary>
public readonly record struct CombatOutcome(bool AttackerWon, bool DefenderKilled, int AttackerPower, int DefenderPower);

/// <summary>
/// Pure combat resolution from the issue's table. All calculations use the PRE-attack values A and D; integer
/// math in 64 bits (no overflow), floor rounding, results clamped to [0, maxPower]. A zero-power survivor stays
/// alive — there is no implicit death rule.
/// <code>
/// A &gt; D : attacker = A + floor(reward% x D)    defender = dead
/// A &lt;= D: attacker = floor((100 - penalty)% x A)  defender = D - floor(damage% x A)
/// </code>
/// </summary>
public static class CombatRules
{
    public static CombatOutcome Resolve(int attackerPower, int defenderPower, CombatRates rates, int maxPower)
    {
        long a = Math.Max(0, attackerPower);
        long d = Math.Max(0, defenderPower);
        if (a > d)
        {
            var reward = Percent(d, rates.KillRewardPercent);
            return new CombatOutcome(true, true, Clamp(a + reward, maxPower), 0);
        }

        var attackerAfter = Percent(a, 100 - rates.FailPenaltyPercent);
        var defenderAfter = d - Percent(a, rates.DefenderDamagePercent);
        return new CombatOutcome(false, false, Clamp(attackerAfter, maxPower), Clamp(defenderAfter, maxPower));
    }

    /// <summary>floor(value x percent / 100) for non-negative inputs; negative percents count as zero.</summary>
    public static long Percent(long value, int percent)
        => value * Math.Max(0, percent) / 100;

    private static int Clamp(long value, int maxPower)
        => (int)Math.Clamp(value, 0, maxPower);
}
