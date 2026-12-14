using DotBoxD.Capabilities;

namespace DotBoxD.Kernels.Policies;

internal sealed class SandboxCapabilityPolicyState
{
    public PluginIdentity? Identity { get; private set; }
    public long Version { get; private set; } = 1;
    public CapabilityPolicy? Policy { get; private set; }

    public void SetPlugin(PluginIdentity identity)
    {
        if (Policy is not null && Policy.Identity != identity)
        {
            throw new ArgumentException("Identity conflicts with the shared policy.", nameof(identity));
        }
        Identity = identity ?? throw new ArgumentNullException(nameof(identity));
    }

    public void SetVersion(long version)
    {
        if (version < 1 || (Policy is not null && Policy.Version != version))
        {
            throw new ArgumentOutOfRangeException(nameof(version));
        }

        Version = version;
    }

    public void SetPolicy(CapabilityPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);
        if (Identity is not null &&
            (!string.Equals(Identity.Id, policy.Identity.Id, StringComparison.Ordinal) ||
             !string.Equals(Identity.Version, policy.Identity.Version, StringComparison.Ordinal)))
        {
            throw new ArgumentException("Shared capability policy identity must match the plugin identity.", nameof(policy));
        }

        Policy = policy;
        Identity ??= policy.Identity;
        Version = policy.Version;
    }
}
