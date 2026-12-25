using DotBoxD.Capabilities;

namespace DotBoxD.Plugins.Packaging;

/// <summary>
/// An artifact that <see cref="PluginTrustPolicy.Verify"/> accepted, with its imported package. It is evidence of
/// origin only: install-time IR validation and capability grants still decide what the plugin may do.
/// </summary>
public sealed class VerifiedPluginArtifact
{
    internal VerifiedPluginArtifact(PluginArtifact artifact, PluginPackage package, bool isSigned)
    {
        Artifact = artifact;
        Package = package;
        IsSigned = isSigned;
        Identity = new PluginIdentity(artifact.PluginId, artifact.Version);
    }

    /// <summary>The accepted envelope.</summary>
    public PluginArtifact Artifact { get; }

    /// <summary>The package imported from <see cref="PluginArtifact.PackageJson"/>.</summary>
    public PluginPackage Package { get; }

    /// <summary>The identity to publish a capability policy for. It matches the package.</summary>
    public PluginIdentity Identity { get; }

    /// <summary>Whether an approved key signed the artifact. False means the host allowed it unsigned.</summary>
    public bool IsSigned { get; }

    /// <summary>The authenticated publisher, or null when unsigned because the claim is then unproven.</summary>
    public string? Publisher => IsSigned ? Artifact.Publisher : null;
}
