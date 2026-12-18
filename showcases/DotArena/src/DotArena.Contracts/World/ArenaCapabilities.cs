namespace DotArena.Contracts;

/// <summary>
/// Capability ids used by the world surface. The host's policy grants a subset of these to each plugin session;
/// a grant is a capability, never a privilege level. Kept as constants so the SDK attributes and the host
/// policy cannot drift.
/// </summary>
public static class ArenaCapabilities
{
    public const string DotHandle = "arena.dot.read.handle";
    public const string DotNearby = "arena.dot.read.nearby";
    public const string DotPublic = "arena.dot.read.public";

    /// <summary>Publish a host-computed strength band to a Scanner holder. Granted to perk plugins only.</summary>
    public const string ScanReveal = "arena.scan.reveal";

    /// <summary>Exact hidden power. Privileged diagnostics only — never granted to plugin sessions.</summary>
    public const string ExactPower = "arena.admin.read.power";

    public const string BotSelf = "arena.bot.read.self";
    public const string BotSense = "arena.bot.read.sense";
    public const string BotIntent = "arena.bot.write.intent";

    /// <summary>
    /// Offer perks to players, contribute their UI panels and install the hooks that compute them. Perk hooks run
    /// inside the game tick, so only plugins the operator configured as perk providers get this.
    /// </summary>
    public const string PerkOffer = "arena.perk.offer";

    /// <summary>Per-viewer reads used by plugin-contributed UI kernels.</summary>
    public const string UiScanSummary = "arena.ui.scan.read";
}
