namespace DotBoxD.Capabilities;

/// <summary>Host-owned session and cancellation token for in-flight broker work.</summary>
/// <remarks>
/// <see cref="CapabilityPolicyStore.OpenSession"/> returns a lease for its current snapshot. A host that
/// manages its own snapshots can construct a lease directly for any <see cref="CapabilityPolicy"/>,
/// including a hand-built policy whose <see cref="CapabilityPolicy.RevocationToken"/> it cancels.
/// </remarks>
public sealed class CapabilitySessionLease : IDisposable
{
    private readonly CancellationTokenSource _source;
    private int _disposed;

    /// <summary>
    /// Opens a session for <paramref name="policy"/>. The session token is cancelled when the policy's
    /// <see cref="CapabilityPolicy.RevocationToken"/> is cancelled or this lease is disposed.
    /// </summary>
    public CapabilitySessionLease(CapabilityPolicy policy)
    {
        if (policy is null)
        {
            throw new ArgumentNullException(nameof(policy));
        }

        _source = CancellationTokenSource.CreateLinkedTokenSource(policy.RevocationToken, default);
        Session = new CapabilitySession(policy.Identity, policy.Version, _source.Token)
        {
            PolicyToken = policy.RevocationToken,
            PolicySnapshot = policy.SnapshotIdentity
        };
    }

    public CapabilitySession Session { get; }

    public CancellationToken CancellationToken => Session.RevocationToken;

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            CapabilityPolicyStore.Cancel(_source);
            _source.Dispose();
        }
    }
}
