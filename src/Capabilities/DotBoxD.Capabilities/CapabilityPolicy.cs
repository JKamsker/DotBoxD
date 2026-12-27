namespace DotBoxD.Capabilities;

/// <summary>A permission requested by a plugin manifest.</summary>
public sealed record CapabilityRequest
{
    public CapabilityRequest(string id, string? description = null)
    {
        Id = CapabilityIdentifiers.Validate(id);
        Description = description;
    }

    public string Id { get; }

    public string? Description { get; }
}

/// <summary>An administrator-approved permission scoped to a resource and action.</summary>
public sealed record CapabilityGrant
{
    public CapabilityGrant(
        string id,
        string resource = "*",
        IReadOnlyCollection<string>? actions = null,
        DateTimeOffset? expiresAt = null)
    {
        Id = CapabilityIdentifiers.Validate(id);
        Resource = CapabilityIdentifiers.ValidateResource(resource);
        Actions = CapabilityIdentifiers.SnapshotActions(actions);
        ExpiresAt = expiresAt;
    }

    public string Id { get; }

    public string Resource { get; }

    public IReadOnlyCollection<string> Actions { get; }

    public DateTimeOffset? ExpiresAt { get; }

    public bool IsActive(DateTimeOffset now) => ExpiresAt is null || ExpiresAt > now;

    /// <summary>Whether this grant permits every resource and every action.</summary>
    public bool IsUnscoped => string.Equals(Resource, "*", StringComparison.Ordinal) && Actions.Contains("*");

    public bool Allows(string resource, string action)
    {
        if (string.IsNullOrWhiteSpace(resource) ||
            string.IsNullOrWhiteSpace(action) ||
            !CapabilityIdentifiers.Matches(Resource, resource))
        {
            return false;
        }

        return Actions.Contains("*") || Actions.Contains(action);
    }
}

/// <summary>Immutable requested and administrator-granted permissions for one plugin version.</summary>
public sealed record CapabilityPolicy
{
    public CapabilityPolicy(
        PluginIdentity identity,
        long version,
        IEnumerable<CapabilityRequest> requested,
        IEnumerable<CapabilityGrant> grants)
    {
        Identity = identity ?? throw new ArgumentNullException(nameof(identity));
        if (version < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(version), "Policy versions start at one.");
        }

        Version = version;
        Requested = Snapshot(requested, nameof(requested));
        Grants = Snapshot(grants, nameof(grants));
    }

    // A record clone represents a new policy snapshot. In particular, it must not inherit the
    // identity used to bind a store-created session to the snapshot it opened against.
    private CapabilityPolicy(CapabilityPolicy original)
    {
        if (original is null)
        {
            throw new ArgumentNullException(nameof(original));
        }

        Identity = original.Identity;
        Version = original.Version;
        Requested = original.Requested;
        Grants = original.Grants;
        RevocationToken = original.RevocationToken;
        IssuerId = original.IssuerId;
        Revoked = original.Revoked;
        RevocationState = original.RevocationState;
        SnapshotIdentity = new object();
    }

    public PluginIdentity Identity { get; }

    public long Version { get; }

    public IReadOnlyList<CapabilityRequest> Requested { get; }

    public IReadOnlyList<CapabilityGrant> Grants { get; }

    /// <summary>
    /// Host-owned revocation signal. Cancelling it revokes this snapshot: bound sessions, peers,
    /// workers and installed kernels stop. <see cref="CapabilityPolicyStore"/> sets it for the
    /// policies it publishes. A hand-built policy can supply a token the host cancels and open
    /// sessions with <see cref="CapabilitySessionLease(CapabilityPolicy)"/>.
    /// </summary>
    public CancellationToken RevocationToken { get; init; }

    /// <summary>
    /// Identifies the issuer of this snapshot, such as one <see cref="CapabilityPolicyStore"/>.
    /// Snapshots from different issuers never share a kernel policy hash or a cached plan, even with
    /// the same plugin identity and version. <see cref="Guid.Empty"/> marks an unmanaged snapshot.
    /// </summary>
    public Guid IssuerId { get; init; }

    public bool Revoked { get; init; }

    /// <summary>Internal identity that distinguishes equal unmanaged policy snapshots.</summary>
    internal object SnapshotIdentity { get; } = new();

    // Store-issued snapshots share this flag with the store so revocation becomes visible under the
    // store lock, before cancellation callbacks run outside it.
    internal CapabilityRevocationState? RevocationState { get; init; }

    private static IReadOnlyList<T> Snapshot<T>(IEnumerable<T> values, string parameterName)
    {
        if (values is null)
        {
            throw new ArgumentNullException(parameterName);
        }

        var snapshot = values.ToArray();
        if (snapshot.Any(value => value is null))
        {
            throw new ArgumentException("Policy entries must be non-null.", parameterName);
        }
        return Array.AsReadOnly(snapshot);
    }
}

internal sealed class CapabilityRevocationState
{
    private int _revoked;

    public void MarkRevoked() => Volatile.Write(ref _revoked, 1);

    public static bool IsRevoked(CapabilityPolicy policy)
        => policy.RevocationState is { } state && Volatile.Read(ref state._revoked) != 0;
}

internal static class CapabilityIdentifiers
{
    public static string Validate(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("Capability identifiers cannot be empty.", nameof(value));
        }

        return value.Trim();
    }

    public static string ValidateResource(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("Capability resources cannot be empty.", nameof(value));
        }

        return value.Trim();
    }

    public static IReadOnlyCollection<string> SnapshotActions(IReadOnlyCollection<string>? actions)
    {
        if (actions is null || actions.Count == 0)
        {
            return Array.AsReadOnly(new[] { "*" });
        }

        var result = new HashSet<string>(StringComparer.Ordinal);
        foreach (var action in actions)
        {
            if (string.IsNullOrWhiteSpace(action))
            {
                throw new ArgumentException("Capability actions cannot be empty.", nameof(actions));
            }

            result.Add(action.Trim());
        }

        return Array.AsReadOnly(result.ToArray());
    }

    public static bool Matches(string pattern, string value)
    {
        if (string.Equals(pattern, "*", StringComparison.Ordinal) ||
            string.Equals(pattern, value, StringComparison.Ordinal))
        {
            return true;
        }

        return (pattern.EndsWith(".*", StringComparison.Ordinal) ||
                pattern.EndsWith("/*", StringComparison.Ordinal)) &&
            value.StartsWith(pattern[..^1], StringComparison.Ordinal);
    }
}
