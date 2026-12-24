using DotArena.Contracts.Ipc;

namespace DotArena.Plugins.Perks;

/// <summary>
/// The whole plugin facade: one line. The generator derives the RPC proxy of <see cref="IArenaWorld"/>, the
/// <c>Setup</c> accumulator, lifecycle (<c>StartAsync</c>/<c>HoldUntilShutdownAsync</c>/<c>InvokeAsync</c>) and
/// <c>PerksPluginServerBuilder</c> from it.
/// </summary>
[GeneratePluginServer(Context = typeof(PerksPluginContext), ControlService = typeof(IArenaPluginControlService))]
public partial class PerksPluginServer : IArenaWorld;

/// <summary>Server-context helpers available to lowered chains (none needed yet).</summary>
public sealed partial class PerksPluginContext;
