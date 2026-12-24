namespace DotBoxD.Capabilities;

/// <summary>Thread-safe host-owned policy store with monotonic versions and revocation.</summary>
/// <remarks>
/// Replacement and revocation become visible atomically under the store lock: once
/// <see cref="Publish"/> or <see cref="Revoke"/> updates the store, <see cref="CapabilityAuthorizer.IsCurrent"/>
/// rejects the previous snapshot even before its <see cref="CapabilityPolicy.RevocationToken"/> callbacks
/// have run. The token is cancelled after the lock is released so observer callbacks cannot deadlock
/// against store calls made on other threads.
/// </remarks>
public sealed class CapabilityPolicyStore : IDisposable
{
    private readonly object _gate = new();
    private readonly Guid _issuerId = Guid.NewGuid();
    private readonly Dictionary<string, CapabilityPolicy> _policies = new(StringComparer.Ordinal);
    private readonly Dictionary<string, CancellationTokenSource> _cancellations = new(StringComparer.Ordinal);
    private int _disposed;

    /// <summary>Distinguishes snapshots issued by this store from equal snapshots issued elsewhere.</summary>
    public Guid IssuerId => _issuerId;

    public CapabilityPolicy Publish(
        PluginIdentity identity,
        IEnumerable<CapabilityRequest> requested,
        IEnumerable<CapabilityGrant> grants)
    {
        ThrowIfDisposed();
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
            ThrowIfDisposed();
            var version = _policies.TryGetValue(identity.Id, out var current) ? checked(current.Version + 1) : 1;
            policy = new CapabilityPolicy(identity, version, requests, permissions);
            var source = new CancellationTokenSource();
            policy = policy with
            {
                RevocationToken = source.Token,
                IssuerId = _issuerId,
                RevocationState = new CapabilityRevocationState()
            };

            current?.RevocationState?.MarkRevoked();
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
        catch (ObjectDisposedException)
        {
            // Disposal already invalidated the source and its sessions.
        }
    }

    /// <summary>Opens a host-created session whose token is cancelled on revoke or policy replacement.</summary>
    public CapabilitySessionLease OpenSession(PluginIdentity identity)
    {
        ThrowIfDisposed();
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
        ThrowIfDisposed();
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
        ThrowIfDisposed();
        CancellationTokenSource? cancellation;
        lock (_gate)
        {
            if (!_policies.TryGetValue(pluginId, out var policy) || policy.Revoked)
            {
                return false;
            }

            policy.RevocationState?.MarkRevoked();
            _policies[pluginId] = policy with { Revoked = true };
            _cancellations.TryGetValue(pluginId, out cancellation);
        }

        Cancel(cancellation);
        return true;
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        CancellationTokenSource[] cancellations;
        lock (_gate)
        {
            foreach (var policy in _policies.Values)
            {
                policy.RevocationState?.MarkRevoked();
            }

            cancellations = _cancellations.Values.ToArray();
            _policies.Clear();
            _cancellations.Clear();
        }

        foreach (var cancellation in cancellations)
        {
            Cancel(cancellation);
            cancellation.Dispose();
        }
    }

    private void ThrowIfDisposed()
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            throw new ObjectDisposedException(nameof(CapabilityPolicyStore));
        }
    }
}
