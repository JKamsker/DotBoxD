using DotArena.Contracts.Ipc;

namespace DotArena.Plugins.Perks.Perks;

/// <summary>The perks this plugin offers. Ids are stable wire identities; text is player-facing.</summary>
internal static class PerkCatalog
{
    public const string Armor = "armor";
    public const string Speedster = "speedster";
    public const string RapidStrike = "rapid-strike";
    public const string Piercing = "piercing";
    public const string Adrenaline = "adrenaline";
    public const string Scanner = "scanner";

    public static PerkDescriptor[] All { get; } =
    [
        new(Armor, "Armor", "Take half damage when you survive an attack."),
        new(Speedster, "Speedster", "+40% movement speed, -25% passive growth."),
        new(RapidStrike, "Rapid Strike", "Attack cooldown 3s -> ~2s (host minimum applies)."),
        new(Piercing, "Piercing", "Deal +10 points of damage to a defender that survives."),
        new(Adrenaline, "Adrenaline", "+30% speed for 3 seconds after any fight."),
        new(Scanner, "Scanner", "Coarse weaker/similar/stronger hints for nearby dots.")
    ];
}
