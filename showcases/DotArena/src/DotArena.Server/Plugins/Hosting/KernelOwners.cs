using System.Collections.Concurrent;
using DotArena.Server.Plugins.State;
using DotBoxD.Plugins;
using DotBoxD.Plugins.Kernel;

namespace DotArena.Server.Plugins.Hosting;

/// <summary>
/// Which plugin identity installed a kernel. DotBoxD tags every installed kernel with the <see cref="PluginSession"/>
/// that owns it; the supervisor registers each session under its plugin's name, so host code can ask "whose kernel is
/// this?" without trusting anything the package says about itself.
/// It also records which plugin a kernel id belongs to. DotBoxD keeps kernel ids in one namespace and refuses an id
/// another live session holds, so without a lasting owner one plugin could install kernels under another plugin's
/// ids while that plugin is stopped or restarting, and its next start would fail on every install. An id belongs to
/// the first plugin that successfully installs a kernel under it, for the host's lifetime. A package that is
/// refused claims nothing.
/// </summary>
public sealed class KernelOwners
{
    /// <summary>Kernel ids one plugin may ever claim; its packages have fixed ids, so this is several restarts' worth.</summary>
    public const int MaxKernelIdsPerPlugin = 64;

    private readonly ConcurrentDictionary<PluginSession, string> _names = new();
    private readonly NameClaims _ids = new(reserved: null, MaxKernelIdsPerPlugin);

    /// <summary>Whether <paramref name="pluginName"/> owns <paramref name="kernelId"/>, claiming the id if it is free.</summary>
    public bool TryClaimId(string kernelId, string pluginName)
    {
        lock (_ids)
        {
            return _ids.TryClaim(kernelId, pluginName);
        }
    }

    /// <summary>Whether <paramref name="pluginName"/> may install under <paramref name="kernelId"/>. Claims nothing.</summary>
    public bool MayInstall(string kernelId, string pluginName)
    {
        lock (_ids)
        {
            return _ids.CanClaim(kernelId, pluginName);
        }
    }

    public void Register(PluginSession session, string pluginName) => _names[session] = pluginName;

    public void Unregister(PluginSession session) => _names.TryRemove(session, out _);

    /// <summary>The plugin that installed <paramref name="kernel"/>, or <see langword="null"/> for a host-owned kernel.</summary>
    public string? NameOf(InstalledKernel kernel)
        => kernel.OwnerId is PluginSession session && _names.TryGetValue(session, out var name) ? name : null;
}
