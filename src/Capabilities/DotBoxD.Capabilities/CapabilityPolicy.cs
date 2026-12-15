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

    public PluginIdentity Identity { get; }

    public long Version { get; }

    public IReadOnlyList<CapabilityRequest> Requested { get; }

    public IReadOnlyList<CapabilityGrant> Grants { get; }

    public CancellationToken RevocationToken { get; internal init; }

    public bool Revoked { get; init; }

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
