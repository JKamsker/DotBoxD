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
    /// <summary>Conventional per-entity RPC: several round trips per bot, logic in the worker.</summary>
    public const int PerEntityRpc = 1;

    /// <summary>Conventional batched RPC: one round trip returning raw nearby state, logic in the worker.</summary>
    public const int BatchedRpc = 2;

    /// <summary>DotBoxD pushdown: one round trip into a sandboxed server extension returning only selections.</summary>
    public const int Pushdown = 3;

    public static string Name(int mode) => mode switch
    {
        PerEntityRpc => "per-entity RPC",
        BatchedRpc => "batched RPC",
        Pushdown => "pushdown (server extension)",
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
