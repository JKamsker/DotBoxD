using DotBoxD.Capabilities;
using Xunit;

namespace DotBoxD.Services.Tests.Capabilities;

public sealed class CapabilityPolicyCloneBindingSurpriseTests
{
    [Fact]
    public void ManagedPolicyCloneCannotStripItsSessionBinding()
    {
        using var store = new CapabilityPolicyStore();
        var identity = new PluginIdentity("files.plugin", "1.0.0");
        var policy = store.Publish(
            identity,
            [new CapabilityRequest("file.read")],
            [new CapabilityGrant("file.read", "private/*", ["read"])]);
        using var lease = store.OpenSession(identity);

        var cloneWithoutRevocationToken = policy with { RevocationToken = default };

        Assert.True(CapabilityAuthorizer.IsCurrent(policy, lease.Session));
        Assert.True(CapabilityAuthorizer.Authorize(
            policy,
            lease.Session,
            "file.read",
            "private/data.txt",
            "read",
            DateTimeOffset.UtcNow).Allowed);
        Assert.False(CapabilityAuthorizer.IsCurrent(cloneWithoutRevocationToken, lease.Session));
        Assert.False(CapabilityAuthorizer.Authorize(
            cloneWithoutRevocationToken,
            lease.Session,
            "file.read",
            "private/data.txt",
            "read",
            DateTimeOffset.UtcNow).Allowed);
    }
}
