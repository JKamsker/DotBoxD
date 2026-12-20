using DotBoxD.Capabilities;
using Xunit;

namespace DotBoxD.Services.Tests.Capabilities;

public sealed class CapabilityLifecycleHardeningTests
{
    private static readonly PluginIdentity Identity = new("hardening", "1");

    [Fact]
    public void HandBuiltPolicyIsRevocableThroughItsOwnTokenAndPublicLease()
    {
        using var revocation = new CancellationTokenSource();
        var policy = new CapabilityPolicy(Identity, 3, [new("read")], [new("read")])
        {
            RevocationToken = revocation.Token
        };
        using var lease = new CapabilitySessionLease(policy);
        var unrelated = new CapabilitySession(Identity, 3);

        Assert.Equal(policy.RevocationToken, lease.Session.PolicyToken);
        Assert.True(CapabilityAuthorizer.Authorize(policy, lease.Session, "read", "*", "any", DateTimeOffset.UtcNow).Allowed);
        Assert.False(CapabilityAuthorizer.IsCurrent(policy, unrelated));

        revocation.Cancel();

        Assert.True(lease.CancellationToken.IsCancellationRequested);
        Assert.False(CapabilityAuthorizer.IsCurrent(policy, lease.Session));
        Assert.False(CapabilityAuthorizer.Authorize(policy, lease.Session, "read", "*", "any", DateTimeOffset.UtcNow).Allowed);
    }

    [Fact]
    public void HandBuiltSessionCanCarryAConnectionTokenAndThePolicyToken()
    {
        using var revocation = new CancellationTokenSource();
        using var connection = new CancellationTokenSource();
        var policy = new CapabilityPolicy(Identity, 1, [new("read")], [new("read")]) { RevocationToken = revocation.Token };
        var session = new CapabilitySession(Identity, 1, connection.Token) { PolicyToken = revocation.Token };

        Assert.True(CapabilityAuthorizer.IsCurrent(policy, session));
        connection.Cancel();
        Assert.False(CapabilityAuthorizer.IsCurrent(policy, session));
    }

    [Fact]
    public async Task ReplacementIsNeverObservableWhileThePreviousSnapshotStillAuthorizes()
    {
        using var store = new CapabilityPolicyStore();
        var current = store.Publish(Identity, [new("read")], [new("read")]);
        var violations = 0;
        for (var round = 0; round < 200; round++)
        {
            var previous = current;
            using var lease = store.OpenSession(Identity);
            using var observerStarted = new ManualResetEventSlim();
            var observer = Task.Run(() =>
            {
                observerStarted.Set();
                for (var i = 0; i < 2_000; i++)
                {
                    // Once the store shows the replacement, the previous snapshot must already be stale.
                    if (store.TryGet(Identity.Id, out var seen) && seen.Version > previous.Version &&
                        CapabilityAuthorizer.IsCurrent(previous, lease.Session))
                    {
                        Interlocked.Increment(ref violations);
                    }
                }
            });
            observerStarted.Wait();
            current = store.Publish(Identity, [new("read")], [new("read")]);
            await observer;
        }

        Assert.Equal(0, violations);
    }

    [Fact]
    public void RevocationIsVisibleBeforeCancellationCallbacksRunAndCallbacksRunOutsideTheLock()
    {
        using var store = new CapabilityPolicyStore();
        var policy = store.Publish(Identity, [new("read")], [new("read")]);
        using var lease = store.OpenSession(Identity);
        bool? currentInCallback = null;
        bool? storeUsableInCallback = null;
        using var registration = policy.RevocationToken.Register(() =>
        {
            currentInCallback = CapabilityAuthorizer.IsCurrent(policy, lease.Session);
            // A callback that waits on another thread using the store must not deadlock.
            storeUsableInCallback = Task.Run(() => store.TryGet(Identity.Id, out _)).Wait(TimeSpan.FromSeconds(5));
        });

        Assert.True(store.Revoke(Identity.Id));

        Assert.False(currentInCallback);
        Assert.True(storeUsableInCallback);
    }

    [Fact]
    public void FailedReplacementLeavesTheCurrentPolicyAndItsSessionsUsable()
    {
        using var store = new CapabilityPolicyStore();
        var current = store.Publish(Identity, [new("read")], [new("read")]);
        using var existingLease = store.OpenSession(Identity);

        var exception = Assert.Throws<ArgumentException>(() =>
            store.Publish(Identity, new CapabilityRequest[] { null! }, [new("read")]));

        Assert.Equal("requested", exception.ParamName);
        Assert.True(store.TryGet(Identity.Id, out var stored));
        Assert.Same(current, stored);
        Assert.False(existingLease.CancellationToken.IsCancellationRequested);
        Assert.True(CapabilityAuthorizer.IsCurrent(current, existingLease.Session));
        using var newLease = store.OpenSession(Identity);
        Assert.True(CapabilityAuthorizer.IsCurrent(current, newLease.Session));

        var replacement = store.Publish(Identity, [new("read")], [new("read")]);

        Assert.Equal(current.Version + 1, replacement.Version);
    }

    [Fact]
    public void StoresStampTheirIssuerAndUnscopedAdmissionIgnoresScopedGrants()
    {
        using var first = new CapabilityPolicyStore();
        using var second = new CapabilityPolicyStore();
        var left = first.Publish(Identity, [new("op")], [new("op", "channel-a", ["send"])]);
        var right = second.Publish(Identity, [new("op")], [new("op")]);
        using var leftLease = first.OpenSession(Identity);
        using var rightLease = second.OpenSession(Identity);

        Assert.Equal(first.IssuerId, left.IssuerId);
        Assert.NotEqual(left.IssuerId, right.IssuerId);
        Assert.True(CapabilityAuthorizer.AllowsOperation(left, leftLease.Session, "op"));
        Assert.False(CapabilityAuthorizer.AllowsUnscopedOperation(left, leftLease.Session, "op"));
        Assert.True(CapabilityAuthorizer.AllowsUnscopedOperation(right, rightLease.Session, "op"));
    }

    [Fact]
    public void AuthorizeReportsTheLatestExpiryAmongMatchingGrants()
    {
        var now = DateTimeOffset.UtcNow;
        var policy = new CapabilityPolicy(Identity, 1, [new("op")],
        [
            new("op", "r", ["a"], now.AddMinutes(1)),
            new("op", "r", ["a"], now.AddMinutes(5)),
            new("op", "other", ["a"])
        ]);
        var session = new CapabilitySession(Identity, 1);

        Assert.Equal(now.AddMinutes(5), CapabilityAuthorizer.Authorize(policy, session, "op", "r", "a", now).ExpiresAt);
        Assert.Null(CapabilityAuthorizer.Authorize(policy, session, "op", "other", "a", now).ExpiresAt);
    }
}
