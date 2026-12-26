namespace DotBoxD.Capabilities;

/// <summary>Authenticated session context used for authorization. The host creates this value.</summary>
public sealed record CapabilitySession(
    PluginIdentity Identity,
    long PolicyVersion,
    CancellationToken RevocationToken = default)
{
    public PluginIdentity Identity { get; } = Identity ?? throw new ArgumentNullException(nameof(Identity));

    public long PolicyVersion { get; } = PolicyVersion > 0
        ? PolicyVersion
        : throw new ArgumentOutOfRangeException(nameof(PolicyVersion));

    /// <summary>
    /// Revocation token of the policy snapshot this session was opened against. Defaults to
    /// <see cref="RevocationToken"/>. When the policy carries a cancelable token, authorization requires
    /// this value to equal <see cref="CapabilityPolicy.RevocationToken"/>, so a session opened against
    /// one policy issuance cannot authorize against another with the same identity and version.
    /// </summary>
    public CancellationToken PolicyToken { get; init; } = RevocationToken;

    /// <summary>Host-owned cancellation signal for policy replacement or revocation.</summary>
    public CancellationToken RevocationToken { get; } = RevocationToken;

    // Lease-created sessions are bound to the exact policy snapshot. This remains internal so
    // manually-created sessions retain the existing public contract for unmanaged policies.
    internal object? PolicySnapshot { get; init; }
}

/// <summary>Result of a capability check, including the policy snapshot that made the decision.</summary>
public sealed record CapabilityDecision(
    bool Allowed,
    string Reason,
    PluginIdentity Identity,
    long PolicyVersion)
{
    /// <summary>
    /// Expiry of the grant that allowed the operation, or <see langword="null"/> when it does not
    /// expire. Long-lived work admitted by this decision, such as a response stream, must stop by then.
    /// </summary>
    public DateTimeOffset? ExpiresAt { get; init; }

    public static CapabilityDecision Denied(CapabilitySession session, string reason)
        => new(false, reason, session.Identity, session.PolicyVersion);
}

/// <summary>Evaluates resource and action permissions against an immutable policy snapshot.</summary>
public static class CapabilityAuthorizer
{
    public static bool IsCurrent(CapabilityPolicy policy, CapabilitySession? session)
        => session is not null && policy is not null && !CapabilityRevocationState.IsRevoked(policy) &&
           IdentityMatches(policy, session) &&
           !policy.Revoked && policy.Version == session.PolicyVersion &&
           IsSnapshotCurrent(policy, session) &&
           IsPolicyTokenCurrent(policy, session) &&
           !session.RevocationToken.IsCancellationRequested;

    /// <summary>
    /// Checks operation admission before a binding resolves its resource and action: some active grant
    /// for <paramref name="capabilityId"/> exists, whatever its resource or actions. Admission alone does
    /// not authorize an operation unless the caller then authorizes the concrete resource and action with
    /// <see cref="Authorize"/>; use <see cref="AllowsUnscopedOperation"/> when no resource is checked.
    /// </summary>
    public static bool AllowsOperation(CapabilityPolicy policy, CapabilitySession session, string capabilityId)
        => IsCurrent(policy, session) && IsRequested(policy, capabilityId) &&
           policy.Grants.Any(grant => CapabilityIdentifiers.Matches(grant.Id, capabilityId) &&
               grant.IsActive(DateTimeOffset.UtcNow));

    /// <summary>
    /// Checks whether an active grant for <paramref name="capabilityId"/> permits every resource and
    /// action. Only such a grant authorizes an operation that does not check a concrete resource.
    /// </summary>
    public static bool AllowsUnscopedOperation(CapabilityPolicy policy, CapabilitySession session, string capabilityId)
        => IsCurrent(policy, session) && IsRequested(policy, capabilityId) &&
           policy.Grants.Any(grant => CapabilityIdentifiers.Matches(grant.Id, capabilityId) &&
               grant.IsUnscoped && grant.IsActive(DateTimeOffset.UtcNow));

    /// <summary>Checks the host-owned session and whether a plugin requested a capability.</summary>
    public static CapabilityDecision AuthorizeRequested(
        CapabilityPolicy policy,
        CapabilitySession session,
        string capabilityId)
    {
        if (policy is null)
        {
            throw new ArgumentNullException(nameof(policy));
        }

        if (session is null)
        {
            throw new ArgumentNullException(nameof(session));
        }
        if (!IdentityMatches(policy, session))
        {
            return CapabilityDecision.Denied(session, "authenticated plugin identity does not match the policy");
        }

        if (!IsCurrent(policy, session))
        {
            return CapabilityDecision.Denied(session, "policy is revoked or stale");
        }

        if (!IsRequested(policy, capabilityId))
        {
            return CapabilityDecision.Denied(session, "capability was not requested by the plugin");
        }

        return new CapabilityDecision(true, "requested", session.Identity, session.PolicyVersion);
    }

    /// <summary>
    /// Authorizes a resource and action. An allowed decision reports the latest expiry among the
    /// matching active grants in <see cref="CapabilityDecision.ExpiresAt"/>.
    /// </summary>
    public static CapabilityDecision Authorize(
        CapabilityPolicy policy,
        CapabilitySession session,
        string capabilityId,
        string resource,
        string action,
        DateTimeOffset now)
    {
        var requested = AuthorizeRequested(policy, session, capabilityId);
        if (!requested.Allowed)
        {
            return requested;
        }

        if (TryGetActiveGrantExpiry(policy, capabilityId, resource, action, now, out var expiresAt))
        {
            return new CapabilityDecision(true, "granted", session.Identity, session.PolicyVersion)
            {
                ExpiresAt = expiresAt
            };
        }

        return CapabilityDecision.Denied(session, "capability, resource, or action is not granted");
    }

    /// <summary>
    /// Explains the decision <see cref="Authorize"/> makes for the same arguments: which check denied it and
    /// what the policy grants instead. Pass <see langword="null"/> for both <paramref name="resource"/> and
    /// <paramref name="action"/> to explain operation admission (<see cref="AllowsOperation"/>) only; a scoped
    /// grant passes that and still denies an operation that needs <see cref="AllowsUnscopedOperation"/>.
    /// The result describes the host's policy, so it is for the host's operator and is not an authorization
    /// token. File and HTTP bindings match resources with their own rules; explain their admission only.
    /// </summary>
    public static CapabilityExplanation Explain(
        CapabilityPolicy policy,
        CapabilitySession? session,
        string capabilityId,
        string? resource,
        string? action,
        DateTimeOffset now)
    {
        if (policy is null)
        {
            throw new ArgumentNullException(nameof(policy));
        }

        if (capabilityId is null)
        {
            throw new ArgumentNullException(nameof(capabilityId));
        }

        if (resource is null != action is null)
        {
            throw new ArgumentException("Supply both a resource and an action, or neither.", nameof(action));
        }

        return CapabilityDenialExplainer.Explain(policy, session, capabilityId, resource, action, now);
    }

    internal static bool IdentityMatches(CapabilityPolicy policy, CapabilitySession session)
        => string.Equals(policy.Identity.Id, session.Identity.Id, StringComparison.Ordinal) &&
           string.Equals(policy.Identity.Version, session.Identity.Version, StringComparison.Ordinal);

    private static bool IsSnapshotCurrent(CapabilityPolicy policy, CapabilitySession session)
        => session.PolicySnapshot is null || ReferenceEquals(session.PolicySnapshot, policy.SnapshotIdentity);

    private static bool IsPolicyTokenCurrent(CapabilityPolicy policy, CapabilitySession session)
        => !policy.RevocationToken.IsCancellationRequested &&
           (!policy.RevocationToken.CanBeCanceled || session.PolicyToken == policy.RevocationToken);

    internal static bool IsRequested(CapabilityPolicy policy, string capabilityId)
        => policy.Requested.Any(request => string.Equals(request.Id, capabilityId, StringComparison.Ordinal));

    private static bool TryGetActiveGrantExpiry(
        CapabilityPolicy policy,
        string capabilityId,
        string resource,
        string action,
        DateTimeOffset now,
        out DateTimeOffset? expiresAt)
    {
        var matched = false;
        expiresAt = null;
        foreach (var grant in policy.Grants)
        {
            if (!CapabilityIdentifiers.Matches(grant.Id, capabilityId) ||
                !grant.IsActive(now) ||
                !grant.Allows(resource, action))
            {
                continue;
            }

            if (grant.ExpiresAt is null)
            {
                expiresAt = null;
                return true;
            }

            if (!matched || grant.ExpiresAt > expiresAt)
            {
                expiresAt = grant.ExpiresAt;
            }

            matched = true;
        }

        return matched;
    }
}
