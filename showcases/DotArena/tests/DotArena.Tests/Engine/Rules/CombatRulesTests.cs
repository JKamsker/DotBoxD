using DotArena.Engine.Rules;

namespace DotArena.Tests.Engine.Rules;

public sealed class CombatRulesTests
{
    private const int MaxPower = 1_000_000;
    private static readonly CombatRates Defaults = new(KillRewardPercent: 25, FailPenaltyPercent: 50, DefenderDamagePercent: 20);

    [Theory]
    [InlineData(120, 100, 145)]
    [InlineData(121, 99, 145)] // floor(0.25 * 99) = 24
    [InlineData(100, 3, 100)] // floor(0.75) = 0
    [InlineData(1, 0, 1)]
    public void Stronger_attacker_kills_and_gains_a_quarter_of_the_defender(int a, int d, int expectedAttacker)
    {
        var outcome = CombatRules.Resolve(a, d, Defaults, MaxPower);

        Assert.Equal(new CombatOutcome(AttackerWon: true, DefenderKilled: true, expectedAttacker, DefenderPower: 0), outcome);
    }

    [Fact]
    public void Weaker_attacker_uses_pre_attack_values_for_both_sides()
    {
        // The defender loses floor(0.2 * 80) = 16 of the PRE-attack A, not 20% of the halved 40.
        var outcome = CombatRules.Resolve(80, 100, Defaults, MaxPower);

        Assert.Equal(new CombatOutcome(AttackerWon: false, DefenderKilled: false, AttackerPower: 40, DefenderPower: 84), outcome);
    }

    [Theory]
    [InlineData(100, 100, 50, 80)]
    [InlineData(99, 99, 49, 80)]
    [InlineData(1, 1, 0, 1)]
    public void Equal_power_is_a_failed_attack(int a, int d, int expectedAttacker, int expectedDefender)
    {
        var outcome = CombatRules.Resolve(a, d, Defaults, MaxPower);

        Assert.False(outcome.AttackerWon);
        Assert.False(outcome.DefenderKilled);
        Assert.Equal(expectedAttacker, outcome.AttackerPower);
        Assert.Equal(expectedDefender, outcome.DefenderPower);
    }

    [Theory]
    [InlineData(81, 100, 40, 84)] // floor(40.5) and 100 - floor(16.2)
    [InlineData(83, 100, 41, 84)] // floor(41.5) and 100 - floor(16.6)
    [InlineData(1, 5, 0, 5)] // floor(0.5) and 5 - floor(0.2)
    [InlineData(9, 10, 4, 9)] // floor(4.5) and 10 - floor(1.8)
    public void Failed_attack_rounds_down(int a, int d, int expectedAttacker, int expectedDefender)
    {
        var outcome = CombatRules.Resolve(a, d, Defaults, MaxPower);

        Assert.Equal(expectedAttacker, outcome.AttackerPower);
        Assert.Equal(expectedDefender, outcome.DefenderPower);
    }

    [Fact]
    public void Winning_power_is_clamped_to_max_power()
    {
        var outcome = CombatRules.Resolve(1000, 999, Defaults, maxPower: 1000);

        Assert.Equal(1000, outcome.AttackerPower);
        Assert.True(outcome.DefenderKilled);
    }

    [Fact]
    public void Surviving_defender_above_max_power_is_clamped()
    {
        var outcome = CombatRules.Resolve(10, 5000, Defaults, maxPower: 1000);

        Assert.Equal(5, outcome.AttackerPower);
        Assert.Equal(1000, outcome.DefenderPower);
    }

    [Fact]
    public void Win_near_int_max_does_not_overflow()
    {
        var outcome = CombatRules.Resolve(int.MaxValue, int.MaxValue - 1, Defaults, int.MaxValue);

        Assert.True(outcome.AttackerWon);
        Assert.Equal(int.MaxValue, outcome.AttackerPower);
    }

    [Fact]
    public void Failure_near_int_max_does_not_overflow()
    {
        var outcome = CombatRules.Resolve(int.MaxValue, int.MaxValue, Defaults, int.MaxValue);

        Assert.Equal(1_073_741_823, outcome.AttackerPower); // floor(0.5 * int.MaxValue)
        Assert.Equal(1_717_986_918, outcome.DefenderPower); // int.MaxValue - floor(0.2 * int.MaxValue)
    }

    [Fact]
    public void Negative_powers_are_treated_as_zero()
    {
        var outcome = CombatRules.Resolve(-50, -10, Defaults, MaxPower);

        Assert.Equal(new CombatOutcome(AttackerWon: false, DefenderKilled: false, AttackerPower: 0, DefenderPower: 0), outcome);
    }

    [Fact]
    public void Defender_reduced_to_zero_survives()
    {
        var fullDamage = Defaults with { DefenderDamagePercent = 100 };

        var outcome = CombatRules.Resolve(50, 50, fullDamage, MaxPower);

        Assert.False(outcome.DefenderKilled);
        Assert.Equal(0, outcome.DefenderPower);
        Assert.Equal(25, outcome.AttackerPower);
    }

    [Fact]
    public void Zero_against_zero_kills_nobody()
    {
        var outcome = CombatRules.Resolve(0, 0, Defaults, MaxPower);

        Assert.Equal(new CombatOutcome(AttackerWon: false, DefenderKilled: false, AttackerPower: 0, DefenderPower: 0), outcome);
    }

    [Fact]
    public void Out_of_range_rates_never_produce_negative_power()
    {
        var wild = new CombatRates(KillRewardPercent: -40, FailPenaltyPercent: 150, DefenderDamagePercent: 400);

        var failed = CombatRules.Resolve(80, 100, wild, MaxPower);
        var won = CombatRules.Resolve(100, 80, wild, MaxPower);

        Assert.Equal(0, failed.AttackerPower);
        Assert.Equal(0, failed.DefenderPower);
        Assert.Equal(100, won.AttackerPower);
    }

    [Theory]
    [InlineData(81L, 50, 40L)]
    [InlineData(99L, 25, 24L)]
    [InlineData(100L, -10, 0L)]
    [InlineData(0L, 100, 0L)]
    public void Percent_floors_and_ignores_negative_percents(long value, int percent, long expected)
        => Assert.Equal(expected, CombatRules.Percent(value, percent));
}
