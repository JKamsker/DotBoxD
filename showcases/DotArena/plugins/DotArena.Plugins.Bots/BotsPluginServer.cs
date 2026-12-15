using DotArena.Contracts.Ipc;

namespace DotArena.Plugins.Bots;

/// <summary>The generated plugin facade for the bots worker (see the perks plugin for the same one-liner).</summary>
[GeneratePluginServer(Context = typeof(BotsPluginContext), ControlService = typeof(IArenaPluginControlService))]
public partial class BotsPluginServer : IArenaWorld;

/// <summary>Server-context helpers available to lowered chains (none needed).</summary>
public sealed partial class BotsPluginContext;
