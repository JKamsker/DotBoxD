namespace DotArena.Server;

/// <summary>Host options (section <c>DotArena</c>). Gameplay balancing lives in section <c>Arena</c>.</summary>
public sealed class DotArenaOptions
{
    /// <summary>Operator token for the admin panel/API. Empty = a random token is generated and printed.</summary>
    public string? AdminToken { get; set; }

    public bool AutoStartPlugins { get; set; } = true;

    /// <summary>Perk ids the operator pre-approves; <c>*</c> approves every offered perk.</summary>
    public List<string> ApprovedPerks { get; set; } = ["*"];

    /// <summary>Initial plugin-bot counts per behavior (spawned once a plugin registers the behavior).</summary>
    public Dictionary<string, int> Bots { get; set; } = new(StringComparer.Ordinal)
    {
        ["hunter"] = 12,
        ["coward"] = 8,
        ["opportunist"] = 8
    };

    public int ViewRadius { get; set; } = 1300;

    public int FrameEveryTicks { get; set; } = 2;

    /// <summary>Players in the arena at once, and from one client address.</summary>
    public int MaxPlayers { get; set; } = 64;

    public int MaxPlayersPerAddress { get; set; } = 8;

    /// <summary>Open player WebSockets plus Blazor connections, in total and from one client address.</summary>
    public int MaxConnections { get; set; } = 512;

    public int MaxConnectionsPerAddress { get; set; } = 16;

    /// <summary>
    /// How plugin workers are sandboxed by the OS: Required (default: a worker that cannot be sandboxed is not
    /// started), Auto (decided once at startup) or Off (plain processes, for trusted plugins only).
    /// </summary>
    public global::DotArena.Server.Plugins.Lifecycle.WorkerIsolationMode WorkerIsolation { get; set; } =
        global::DotArena.Server.Plugins.Lifecycle.WorkerIsolationMode.Required;

    /// <summary>
    /// Ping to simulate between the host and its plugin workers, in milliseconds (0 to 200, default 0: the plain
    /// local pipe). For seeing what round trips cost a plugin that runs on another machine. The host charges a plugin
    /// for the time its event pushes wait for an answer, and stops the bots plugin when each wait takes much longer.
    /// </summary>
    public int SimulatedPingMs { get; set; }

    internal TimeSpan SimulatedPing => SimulatedPingMs is >= 0 and <= 200
        ? TimeSpan.FromMilliseconds(SimulatedPingMs)
        : throw new InvalidOperationException("DotArena:SimulatedPingMs must be between 0 and 200.");

    public List<PluginOptions> Plugins { get; set; } = [];

    public IReadOnlyList<PluginOptions> EffectivePlugins()
        => Plugins.Count > 0 ? Plugins : PluginOptions.Defaults;
}

/// <summary>One installable plugin: its identity, the project to launch, and the capabilities it may be granted.</summary>
public sealed class PluginOptions
{
    public string Name { get; set; } = "";

    public string Project { get; set; } = "";

    public string? DllPath { get; set; }

    public List<string> Grants { get; set; } = [];

    /// <summary>Perk ids reserved for this plugin: no other plugin may offer them, even while this one is stopped.</summary>
    public List<string> Perks { get; set; } = [];

    /// <summary>Bot behaviors reserved for this plugin: no other plugin may register them, even while this one is stopped.</summary>
    public List<string> Behaviors { get; set; } = [];

    public static IReadOnlyList<PluginOptions> Defaults { get; } =
    [
        new()
        {
            Name = "perks",
            Project = "DotArena.Plugins.Perks",
            Grants =
            [
                ArenaCapabilities.DotHandle, ArenaCapabilities.DotNearby, ArenaCapabilities.DotPublic,
                ArenaCapabilities.ScanReveal, ArenaCapabilities.PerkOffer
            ],
            Perks = ["armor", "speedster", "rapid-strike", "piercing", "adrenaline", "scanner"]
        },
        new()
        {
            Name = "bots",
            Project = "DotArena.Plugins.Bots",
            Grants =
            [
                ArenaCapabilities.DotHandle, ArenaCapabilities.DotNearby, ArenaCapabilities.DotPublic,
                ArenaCapabilities.BotSelf, ArenaCapabilities.BotSense, ArenaCapabilities.BotIntent
            ],
            Behaviors = ["hunter", "coward", "opportunist"]
        }
    ];
}
