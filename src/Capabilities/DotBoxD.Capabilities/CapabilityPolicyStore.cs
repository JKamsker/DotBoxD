namespace DotBoxD.Capabilities;

/// <summary>Thread-safe host-owned policy store with monotonic versions and revocation.</summary>
public sealed class CapabilityPolicyStore
{
    private readonly object _gate = new();
    private readonly Dictionary<string, CapabilityPolicy> _policies = new(StringComparer.Ordinal);
    private readonly Dictionary<string, CancellationTokenSource> _cancellations = new(StringComparer.Ordinal);

    public CapabilityPolicy Publish(
        PluginIdentity identity,
        IEnumerable<CapabilityRequest> requested,
        IEnumerable<CapabilityGrant> grants)
    {
        if (identity is null)
        {
            throw new ArgumentNullException(nameof(identity));
        }
        var requests = requested.ToArray();
        var permissions = grants.ToArray();
        CapabilityPolicy policy;
        CancellationTokenSource? previous;
        lock (_gate)
        {
            var version = _policies.TryGetValue(identity.Id, out var current) ? checked(current.Version + 1) : 1;
            var source = new CancellationTokenSource();
            policy = new CapabilityPolicy(identity, version, requests, permissions) { RevocationToken = source.Token };
            _cancellations.TryGetValue(identity.Id, out previous);
            _policies[identity.Id] = policy;
            _cancellations[identity.Id] = source;
        }

        Cancel(previous);
        return policy;
    }

    internal static void Cancel(CancellationTokenSource? source)
    {
        try
        {
            source?.Cancel();
        }
        catch (AggregateException)
        {
            // All callbacks have run. A failing observer cannot roll back revocation.
        }
    }

    /// <summary>Opens a host-created session whose token is cancelled on revoke or policy replacement.</summary>
    public CapabilitySessionLease OpenSession(PluginIdentity identity)
    {
        if (identity is null)
        {
            throw new ArgumentNullException(nameof(identity));
        }
        lock (_gate)
        {
            if (!_policies.TryGetValue(identity.Id, out var policy) ||
                policy.Revoked ||
                !string.Equals(policy.Identity.Version, identity.Version, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("No active policy exists for the plugin identity.");
            }

            return new CapabilitySessionLease(policy);
        }
    }

    public bool TryGet(string pluginId, out CapabilityPolicy policy)
    {
        if (string.IsNullOrWhiteSpace(pluginId))
        {
            policy = null!;
            return false;
        }

        lock (_gate)
        {
            return _policies.TryGetValue(pluginId, out policy!);
        }
    }

    public bool Revoke(string pluginId)
    {
        CancellationTokenSource? cancellation;
        lock (_gate)
        {
            if (!_policies.TryGetValue(pluginId, out var policy) || policy.Revoked)
            {
                return false;
            }

            _policies[pluginId] = policy with { Revoked = true };
            _cancellations.TryGetValue(pluginId, out cancellation);
        }

        Cancel(cancellation);
        return true;
    }
}
