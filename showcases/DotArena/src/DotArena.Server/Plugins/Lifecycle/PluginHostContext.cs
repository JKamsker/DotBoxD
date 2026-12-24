using DotArena.Server.Operator;
using DotArena.Server.Plugins.Hosting;
using DotArena.Server.Plugins.Services;
using DotArena.Server.Plugins.State;
using DotBoxD.Plugins;
using DotBoxD.Plugins.Indexing;

namespace DotArena.Server.Plugins.Lifecycle;

/// <summary>Configured plugin: identity, project to launch, and its capability grants.</summary>
public sealed record PluginDefinition(string Name, string Project, string? DllPath, IReadOnlyList<string> Grants);

/// <summary>Everything a supervisor needs from the host.</summary>
public sealed record PluginHostContext(
    PluginServer Server,
    EventIndexRegistry Index,
    ArenaServices Services,
    UiPanelRegistry Panels,
    ArenaLimits Limits,
    ArenaMetrics Metrics,
    Game.SimulationGate Gate,
    WorkerIsolation Isolation,
    KernelOwners Owners,
    TimeSpan SimulatedPing = default);
