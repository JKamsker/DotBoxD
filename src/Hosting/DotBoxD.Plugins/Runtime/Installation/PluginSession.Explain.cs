using DotBoxD.Plugins.Inspection;

namespace DotBoxD.Plugins;

public sealed partial class PluginSession
{
    /// <summary>
    /// Explains how an install through this session would be decided, without installing. Like
    /// <see cref="PluginServer.ExplainInstallAsync"/>, plus the checks of this session's
    /// <see cref="CapabilitySession"/>. It neither counts against nor reports the session's install limits.
    /// </summary>
    public ValueTask<KernelInspection> ExplainInstallAsync(
        PluginPackage package,
        SandboxPolicy? policy = null,
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        return _server.ExplainInstallCoreAsync(package, policy, CapabilitySession, cancellationToken);
    }
}
