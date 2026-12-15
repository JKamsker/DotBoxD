using System.Collections.Concurrent;
using DotBoxD.Plugins;
using DotBoxD.Plugins.Kernel;

namespace DotArena.Server.Plugins.Hosting;

/// <summary>
/// Which plugin identity installed a kernel. DotBoxD tags every installed kernel with the <see cref="PluginSession"/>
/// that owns it; the supervisor registers each session under its plugin's name, so host code can ask "whose kernel is
/// this?" without trusting anything the package says about itself.
/// </summary>
public sealed class KernelOwners
{
    private readonly ConcurrentDictionary<PluginSession, string> _names = new();

    public void Register(PluginSession session, string pluginName) => _names[session] = pluginName;

    public void Unregister(PluginSession session) => _names.TryRemove(session, out _);

    /// <summary>The plugin that installed <paramref name="kernel"/>, or <see langword="null"/> for a host-owned kernel.</summary>
    public string? NameOf(InstalledKernel kernel)
        => kernel.OwnerId is PluginSession session && _names.TryGetValue(session, out var name) ? name : null;
}
