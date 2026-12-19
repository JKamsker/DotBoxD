namespace DotArena.Engine;

/// <summary>
/// Server-side balancing and limits. The defaults are the issue's prototype values for playtesting, not final
/// decisions; every value is configurable (see <c>appsettings.json</c> in the server).
/// </summary>
public sealed record ArenaConfig
{
    public int Width { get; init; } = 2400;
    public int Height { get; init; } = 2400;
    public int TickRate { get; init; } = 20;
    public int Seed { get; init; } = 1615;

    public int StartPowerMin { get; init; } = 80;
    public int StartPowerMax { get; init; } = 120;
    public int GrowthPerSecond { get; init; } = 2;
    public int MaxPower { get; init; } = 1_000_000;

    public int BaseSpeed { get; init; } = 160;
    public int AttackRange { get; init; } = 110;
    public int CooldownMs { get; init; } = 3000;
    public int MinCooldownMs { get; init; } = 1000;
    public int RespawnDelayMs { get; init; } = 5000;

    public int KillRewardPercent { get; init; } = 25;
    public int FailPenaltyPercent { get; init; } = 50;
    public int DefenderDamagePercent { get; init; } = 20;

    public PercentRange SpeedBounds { get; init; } = new(-50, 100);
    public PercentRange GrowthBounds { get; init; } = new(-90, 200);
    public PercentRange CooldownBounds { get; init; } = new(-50, 200);
    public PercentRange RangeBounds { get; init; } = new(-30, 30);
    public PercentRange PenaltyBounds { get; init; } = new(10, 90);
    public PercentRange DefenderDamageBounds { get; init; } = new(0, 50);
    public PercentRange KillRewardBounds { get; init; } = new(0, 50);

    public int MaxPerksPerDot { get; init; } = 2;
    public int StatRefreshMs { get; init; } = 500;
    public int LoadoutCombatLockMs { get; init; } = 5000;
    public int RecentCombatMs { get; init; } = 3000;
    public int JustSpawnedMs { get; init; } = 3000;

    public int MaxSenseRadius { get; init; } = 600;
    public int MaxNearbyResults { get; init; } = 32;
    public int Drifters { get; init; } = 40;

    public int Ticks(int milliseconds) => Math.Max(0, ((milliseconds * TickRate) + 999) / 1000);

    public void Validate()
    {
        Require(Width >= 200 && Height >= 200, "arena must be at least 200x200");
        Require(TickRate is >= 1 and <= 120, "tick rate must be 1..120");
        Require(StartPowerMin >= 1 && StartPowerMax >= StartPowerMin, "start power range is invalid");
        Require(MaxPower >= StartPowerMax, "max power must be >= start power");
        Require(GrowthPerSecond >= 0 && BaseSpeed > 0 && AttackRange > 0, "growth, speed and range must be positive");
        Require(CooldownMs >= MinCooldownMs && MinCooldownMs > 0, "cooldown must be >= min cooldown > 0");
        Require(KillRewardPercent is >= 0 and <= 100, "kill reward must be 0..100");
        Require(FailPenaltyPercent is >= 0 and <= 100, "fail penalty must be 0..100");
        Require(DefenderDamagePercent is >= 0 and <= 100, "defender damage must be 0..100");
        Require(MaxPerksPerDot is >= 0 and <= 8, "loadout size must be 0..8");
        Require(Drifters is >= 0 and <= 20_000, "drifters must be 0..20000");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new ArgumentException("Invalid arena configuration: " + message);
        }
    }
}

/// <summary>An inclusive percentage range used to clamp composed modifiers.</summary>
public readonly record struct PercentRange(int Min, int Max)
{
    public int Clamp(int value) => Math.Clamp(value, Min, Max);
}
