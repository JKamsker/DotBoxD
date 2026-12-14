using DotBoxD.Capabilities;

namespace DotBoxD.Kernels.Sandbox;

public sealed partial class SandboxContext : IDisposable
{
    public CapabilitySession? CapabilitySession
        => SandboxCapabilitySessionState.Get(this);

    public CapabilityDecision AuthorizeCapability(string capabilityId, string resource, string action)
        => Policy.CapabilityPolicy is { } policy
            ? CapabilityAuthorizer.Authorize(
                policy,
                CapabilitySession ?? throw DenyCapability(capabilityId, "missing host session"),
                capabilityId,
                resource,
                action,
                SandboxPolicy.HostGrantClock)
            : throw new InvalidOperationException("No shared capability policy is attached to this sandbox policy.");

    private void AuthorizeSharedCapability(string capabilityId)
    {
        if (Policy.CapabilityPolicy is not { } policy)
        {
            return;
        }

        if (CapabilitySession is not { } session || !CapabilityAuthorizer.AllowsOperation(policy, session, capabilityId))
        {
            throw DenyCapability(capabilityId, "missing or stale shared capability grant");
        }
    }
}
