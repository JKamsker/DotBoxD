namespace DotBoxD.Capabilities;

/// <summary>Host-owned session and cancellation token for in-flight broker work.</summary>
public sealed class CapabilitySessionLease : IDisposable
{
    private readonly CancellationTokenSource _source;
    private int _disposed;

    internal CapabilitySessionLease(CapabilityPolicy policy)
    {
        _source = CancellationTokenSource.CreateLinkedTokenSource(policy.RevocationToken, default);
        Session = new CapabilitySession(policy.Identity, policy.Version, _source.Token)
        {
            PolicyToken = policy.RevocationToken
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
