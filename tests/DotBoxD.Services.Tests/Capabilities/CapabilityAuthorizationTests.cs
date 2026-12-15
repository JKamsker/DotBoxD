using DotBoxD.Capabilities;
using Xunit;

namespace DotBoxD.Services.Tests.Capabilities;

public sealed class CapabilityAuthorizationTests
{
    [Fact]
    public void SnapshotRequiresItsOwnStoreAndLeaseDisposalIsLocal()
    {
        var store = new CapabilityPolicyStore();
        var identity = new PluginIdentity("local", "1");
        var policy = store.Publish(identity, [new("read")], [new("read")]);
        var other = new CapabilityPolicyStore();
        other.Publish(identity, [new("read")], [new("read")]);
        using var foreign = other.OpenSession(identity);
        using var first = store.OpenSession(identity);
        using var second = store.OpenSession(identity);
        Assert.False(CapabilityAuthorizer.IsCurrent(policy, foreign.Session));
        Assert.False(CapabilityAuthorizer.IsCurrent(policy, new CapabilitySession(identity, policy.Version)));
        first.Dispose();
        Assert.False(CapabilityAuthorizer.IsCurrent(policy, first.Session));
        Assert.True(CapabilityAuthorizer.IsCurrent(policy, second.Session));
        using var registration = second.CancellationToken.Register(() => throw new InvalidOperationException());
        Assert.True(store.Revoke(identity.Id));
        Assert.False(CapabilityAuthorizer.IsCurrent(policy, second.Session));
    }

    [Fact]
    public void AuthorizeRequiresTheAuthenticatedIdentityAndCurrentPolicyVersion()
    {
        var store = new CapabilityPolicyStore();
        var identity = new PluginIdentity("media.plugin", "1.2.0");
        var policy = store.Publish(
            identity,
            new[] { new CapabilityRequest("http.get") },
            new[] { new CapabilityGrant("http.get", "api.example.com", new HashSet<string> { "read" }) });

        using var lease = store.OpenSession(identity);
        var allowed = CapabilityAuthorizer.Authorize(
            policy,
            lease.Session,
            "http.get",
            "api.example.com",
            "read",
            DateTimeOffset.UtcNow);
        var spoofed = CapabilityAuthorizer.Authorize(
            policy,
            new CapabilitySession(new PluginIdentity("other.plugin", identity.Version), policy.Version),
            "http.get",
            "api.example.com",
            "read",
            DateTimeOffset.UtcNow);

        Assert.True(allowed.Allowed);
        Assert.False(spoofed.Allowed);
    }

    [Fact]
    public void RevokeDeniesTheExistingSessionAndPublishInvalidatesItsVersion()
    {
        var store = new CapabilityPolicyStore();
        var identity = new PluginIdentity("files.plugin", "1.0.0");
        var first = store.Publish(
            identity,
            new[] { new CapabilityRequest("file.read") },
            new[] { new CapabilityGrant("file.read", "private/*", new HashSet<string> { "read" }) });
        var session = new CapabilitySession(identity, first.Version);

        Assert.True(store.Revoke(identity.Id));
        Assert.True(store.TryGet(identity.Id, out var revoked));
        Assert.False(CapabilityAuthorizer.Authorize(
            revoked,
            session,
            "file.read",
            "private/data.txt",
            "read",
            DateTimeOffset.UtcNow).Allowed);

        var next = store.Publish(
            identity,
            new[] { new CapabilityRequest("file.read") },
            new[] { new CapabilityGrant("file.read", "private/*", new HashSet<string> { "read" }) });
        Assert.Equal(first.Version + 1, next.Version);
        Assert.False(CapabilityAuthorizer.Authorize(
            next,
            session,
            "file.read",
            "private/data.txt",
            "read",
            DateTimeOffset.UtcNow).Allowed);
    }

    [Fact]
    public void ExpiredAndUnrequestedPermissionsAreDenied()
    {
        var identity = new PluginIdentity("plugin", "1.0.0");
        var policy = new CapabilityPolicy(
            identity,
            1,
            new[] { new CapabilityRequest("http.get") },
            new[]
            {
                new CapabilityGrant(
                    "http.get",
                    "example.com",
                    new HashSet<string> { "read" },
                    DateTimeOffset.UtcNow.AddMinutes(-1)),
                new CapabilityGrant("file.read")
            });
        var session = new CapabilitySession(identity, policy.Version);

        Assert.False(CapabilityAuthorizer.Authorize(policy, session, "http.get", "example.com", "read", DateTimeOffset.UtcNow).Allowed);
        Assert.False(CapabilityAuthorizer.Authorize(policy, session, "file.read", "*", "read", DateTimeOffset.UtcNow).Allowed);
    }

    [Fact]
    public void RevocationCancelsHostCreatedSessions()
    {
        var store = new CapabilityPolicyStore();
        var identity = new PluginIdentity("session.plugin", "1.0.0");
        store.Publish(identity, new[] { new CapabilityRequest("file.read") }, Array.Empty<CapabilityGrant>());
        using var lease = store.OpenSession(identity);

        Assert.False(lease.CancellationToken.IsCancellationRequested);
        Assert.True(store.Revoke(identity.Id));
        Assert.True(lease.CancellationToken.IsCancellationRequested);
        Assert.True(store.TryGet(identity.Id, out var revoked));
        Assert.False(CapabilityAuthorizer.Authorize(
            revoked,
            lease.Session,
            "file.read",
            "*",
            "read",
            DateTimeOffset.UtcNow).Allowed);
    }

    [Fact]
    public void PublishingAReplacementRevokesThePreviousPolicySnapshot()
    {
        var store = new CapabilityPolicyStore();
        var identity = new PluginIdentity("replace.plugin", "1.0.0");
        var first = store.Publish(
            identity,
            new[] { new CapabilityRequest("file.read") },
            new[] { new CapabilityGrant("file.read", "private/*", new[] { "read" }) });
        using var lease = store.OpenSession(identity);

        var next = store.Publish(
            identity,
            new[] { new CapabilityRequest("file.read") },
            new[] { new CapabilityGrant("file.read", "private/*", new[] { "read" }) });

        Assert.False(CapabilityAuthorizer.Authorize(
            first,
            lease.Session,
            "file.read",
            "private/data.txt",
            "read",
            DateTimeOffset.UtcNow).Allowed);
        Assert.Equal(first.Version + 1, next.Version);
    }

    [Fact]
    public void DisposingTheStoreCancelsLeasesAndRejectsNewPolicies()
    {
        var store = new CapabilityPolicyStore();
        var identity = new PluginIdentity("disposed.plugin", "1.0.0");
        store.Publish(identity, [new CapabilityRequest("file.read")], Array.Empty<CapabilityGrant>());
        using var lease = store.OpenSession(identity);

        store.Dispose();

        Assert.True(lease.CancellationToken.IsCancellationRequested);
        Assert.Throws<ObjectDisposedException>(() => store.Publish(
            identity,
            [new CapabilityRequest("file.read")],
            Array.Empty<CapabilityGrant>()));
        Assert.Throws<ObjectDisposedException>(() => store.TryGet(identity.Id, out _));
    }
}
