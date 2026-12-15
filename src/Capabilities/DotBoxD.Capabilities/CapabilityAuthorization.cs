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

    internal CancellationToken PolicyToken { get; init; } = RevocationToken;

    /// <summary>Host-owned cancellation signal for policy replacement or revocation.</summary>
    public CancellationToken RevocationToken { get; } = RevocationToken;
}

/// <summary>Result of a capability check, including the policy snapshot that made the decision.</summary>
public sealed record CapabilityDecision(
    bool Allowed,
    string Reason,
    PluginIdentity Identity,
    long PolicyVersion)
{
    public static CapabilityDecision Denied(CapabilitySession session, string reason)
        => new(false, reason, session.Identity, session.PolicyVersion);
}

/// <summary>Evaluates resource and action permissions against an immutable policy snapshot.</summary>
public static class CapabilityAuthorizer
{
    public static bool IsCurrent(CapabilityPolicy policy, CapabilitySession? session)
        => session is not null && IdentityMatches(policy, session) &&
           !policy.Revoked && policy.Version == session.PolicyVersion &&
           !policy.RevocationToken.IsCancellationRequested &&
           (!policy.RevocationToken.CanBeCanceled || session.PolicyToken == policy.RevocationToken) &&
           !session.RevocationToken.IsCancellationRequested;

    /// <summary>Checks operation admission before a binding resolves its resource and action.</summary>
    public static bool AllowsOperation(CapabilityPolicy policy, CapabilitySession session, string capabilityId)
        => IsCurrent(policy, session) && IsRequested(policy, capabilityId) &&
           policy.Grants.Any(grant => CapabilityIdentifiers.Matches(grant.Id, capabilityId) &&
               grant.IsActive(DateTimeOffset.UtcNow));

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

        if (HasActiveGrant(policy, capabilityId, resource, action, now))
        {
            return new CapabilityDecision(true, "granted", session.Identity, session.PolicyVersion);
        }

        return CapabilityDecision.Denied(session, "capability, resource, or action is not granted");
    }

    private static bool IdentityMatches(CapabilityPolicy policy, CapabilitySession session)
        => string.Equals(policy.Identity.Id, session.Identity.Id, StringComparison.Ordinal) &&
           string.Equals(policy.Identity.Version, session.Identity.Version, StringComparison.Ordinal);

    private static bool IsRequested(CapabilityPolicy policy, string capabilityId)
        => policy.Requested.Any(request => string.Equals(request.Id, capabilityId, StringComparison.Ordinal));

    private static bool HasActiveGrant(
        CapabilityPolicy policy,
        string capabilityId,
        string resource,
        string action,
        DateTimeOffset now)
    {
        foreach (var grant in policy.Grants)
        {
            if (CapabilityIdentifiers.Matches(grant.Id, capabilityId) &&
                grant.IsActive(now) &&
                grant.Allows(resource, action))
            {
                return true;
            }
        }

        return false;
    }
}
