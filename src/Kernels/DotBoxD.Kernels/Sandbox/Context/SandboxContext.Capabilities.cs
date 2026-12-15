using DotBoxD.Capabilities;
using DotBoxD.Kernels.Bindings;

namespace DotBoxD.Kernels.Sandbox;

public sealed partial class SandboxContext : IDisposable
{
    /// <summary>Shared-policy action a binding without a natural resource must be granted on its binding id.</summary>
    public const string BindingInvokeAction = "invoke";

    public CapabilitySession? CapabilitySession
        => SandboxCapabilitySessionState.Get(this);

    /// <summary>
    /// Returns the active IR grant for <paramref name="capabilityId"/>. Under a shared capability policy
    /// this also requires an unscoped shared grant, because the caller checks no concrete resource. A
    /// binding that authorizes its own resource uses <see cref="GetCapabilityForResource"/> instead.
    /// </summary>
    public CapabilityGrant GetCapability(string capabilityId)
    {
        AuthorizeSharedCapability(capabilityId, unscoped: true);
        return GetLocalCapability(capabilityId);
    }

    /// <summary>
    /// Returns the active IR grant after shared-policy operation admission only. The caller must then
    /// authorize its concrete resource and action with <see cref="AuthorizeCapability"/> before acting.
    /// </summary>
    public CapabilityGrant GetCapabilityForResource(string capabilityId)
    {
        AuthorizeSharedCapability(capabilityId, unscoped: false);
        return GetLocalCapability(capabilityId);
    }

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

    // File bindings match paths with the storage broker's shared matcher so both reach the same decision.
    internal CapabilityDecision AuthorizeFileCapability(string capabilityId, string fullPath, string action)
        => Policy.CapabilityPolicy is { } policy
            ? CapabilityResourcePaths.AuthorizeFile(
                policy,
                CapabilitySession ?? throw DenyCapability(capabilityId, "missing host session"),
                capabilityId,
                fullPath,
                action,
                SandboxPolicy.HostGrantClock)
            : throw new InvalidOperationException("No shared capability policy is attached to this sandbox policy.");

    // Generic call admission. A binding that authorizes its natural resource needs only operation
    // admission here; every other binding must be granted `invoke` on its binding id, so a grant scoped
    // to some other resource or action can never authorize a call that checks neither.
    private void AuthorizeSharedBinding(BindingDescriptor descriptor, string capabilityId)
    {
        if (Policy.CapabilityPolicy is not { } policy)
        {
            return;
        }

        var allowed = CapabilitySession is { } session && (descriptor.AuthorizesCapabilityResource
            ? CapabilityAuthorizer.AllowsOperation(policy, session, capabilityId)
            : CapabilityAuthorizer.Authorize(
                policy, session, capabilityId, descriptor.Id, BindingInvokeAction, SandboxPolicy.HostGrantClock).Allowed);
        if (!allowed)
        {
            throw DenyCapability(capabilityId, "missing, stale or out-of-scope shared capability grant");
        }
    }

    private void AuthorizeSharedCapability(string capabilityId, bool unscoped)
    {
        if (Policy.CapabilityPolicy is not { } policy)
        {
            return;
        }

        if (CapabilitySession is not { } session ||
            !(unscoped
                ? CapabilityAuthorizer.AllowsUnscopedOperation(policy, session, capabilityId)
                : CapabilityAuthorizer.AllowsOperation(policy, session, capabilityId)))
        {
            throw DenyCapability(capabilityId, "missing, stale or out-of-scope shared capability grant");
        }
    }
}
