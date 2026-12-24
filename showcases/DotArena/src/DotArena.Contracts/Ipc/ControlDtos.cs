using MessagePack;

namespace DotArena.Contracts.Ipc;

[MessagePackObject]
public readonly struct LiveSettingUpdate
{
    [SerializationConstructor]
    public LiveSettingUpdate(string name, string value)
    {
        Name = name;
        Value = value;
    }

    [Key(0)]
    public string Name { get; }

    [Key(1)]
    public string Value { get; }
}

/// <summary>A perk a plugin offers: a stable id plus player-facing text.</summary>
[MessagePackObject]
public sealed record PerkDescriptor(
    [property: Key(0)] string Id,
    [property: Key(1)] string Name,
    [property: Key(2)] string Description);

[MessagePackObject]
public sealed record BotAssignment(
    [property: Key(0)] string BotId,
    [property: Key(1)] string Behavior);

/// <summary>Sensing execution modes compared by the showcase.</summary>
public static class SensingModes
{
    /// <summary>The host's simple API, used directly: several calls per bot, logic in the worker.</summary>
    public const int PerEntityRpc = 1;

    /// <summary>
    /// A batch endpoint the host author built for exactly this plugin: one round trip, logic in the worker. A
    /// reference point, not something a plugin author can count on: a host cannot foresee every plugin's needs.
    /// </summary>
    public const int BatchedRpc = 2;

    /// <summary>DotBoxD pushdown: the plugin's kernel uses the simple API inside the host; only selections come back.</summary>
    public const int Pushdown = 3;

    /// <summary>The simple API with as few waits as it allows, at the price of a more complicated client.</summary>
    public const int TunedPerEntityRpc = 4;

    /// <summary>Every mode, in the order a comparison runs and shows them.</summary>
    public static IReadOnlyList<int> All { get; } = [PerEntityRpc, TunedPerEntityRpc, Pushdown, BatchedRpc];

    public static bool IsKnown(int mode) => All.Contains(mode);

    public static string Name(int mode) => mode switch
    {
        PerEntityRpc => "simple API",
        TunedPerEntityRpc => "simple API, tuned client",
        Pushdown => "pushdown (server extension)",
        BatchedRpc => "purpose-built batch endpoint",
        _ => "unknown"
    };
}

[MessagePackObject]
public sealed record BotDirective(
    [property: Key(0)] int Mode,
    [property: Key(1)] int ComparisonId,
    [property: Key(2)] int ComparisonIterations,
    [property: Key(3)] int SenseRadius);

/// <summary>
/// One measured sensing pass, measured in the worker. <see cref="Checksum"/> hashes the selections so modes can
/// be checked for equivalent output.
/// </summary>
[MessagePackObject]
public sealed record SensingReport(
    [property: Key(0)] int Mode,
    [property: Key(1)] int Bots,
    [property: Key(2)] int Iterations,
    [property: Key(3)] int RoundTrips,
    [property: Key(4)] double ElapsedMs,
    [property: Key(5)] int Selections,
    [property: Key(6)] long Checksum);
