using DotBoxD.Capabilities;
using Xunit;

namespace DotBoxD.Services.Tests.Capabilities;

public sealed class CapabilityPolicySnapshotBindingSurpriseTests
{
    [Fact]
    public void SessionFromAnotherUnmanagedSnapshotCannotAuthorizeItsGrant()
    {
        var identity = new PluginIdentity("files.plugin", "1.0.0");
        var policyWithGrant = new CapabilityPolicy(
            identity,
            1,
            [new CapabilityRequest("file.read")],
            [new CapabilityGrant("file.read", "private/*", ["read"])]);
        var policyWithoutGrant = new CapabilityPolicy(
            identity,
            1,
            [new CapabilityRequest("file.read")],
            []);

        using var lease = new CapabilitySessionLease(policyWithoutGrant);

        Assert.False(CapabilityAuthorizer.IsCurrent(policyWithGrant, lease.Session));
        Assert.False(CapabilityAuthorizer.Authorize(
            policyWithGrant,
            lease.Session,
            "file.read",
            "private/data.txt",
            "read",
            DateTimeOffset.UtcNow).Allowed);
    }
}
