namespace DotBoxD.Capabilities;

/// <summary>Why a capability check was denied. New reasons may be added, and the numeric order has no meaning.</summary>
public enum CapabilityDenialReason
{
    /// <summary>The check was allowed.</summary>
    None,

    /// <summary>No host session was supplied, so nothing can be authorized.</summary>
    SessionMissing,

    /// <summary>The session, or the package being installed, has another plugin id or version than the policy.</summary>
    IdentityMismatch,

    /// <summary>The policy or session was revoked, or the session was opened against another policy snapshot.</summary>
    PolicyNotCurrent,

    /// <summary>The plugin never requested the capability, so a grant for it has no effect.</summary>
    NotRequested,

    /// <summary>No grant covers the capability id.</summary>
    NotGranted,

    /// <summary>A grant covers the check, but it has expired.</summary>
    GrantExpired,

    /// <summary>The grants for the capability, active or expired, are for other resources.</summary>
    ResourceNotGranted,

    /// <summary>The grants for this resource, active or expired, are for other actions.</summary>
    ActionNotGranted
}

/// <summary>
/// Host-side explanation of one capability check. <see cref="Detail"/> names grants, resources and
/// expiry times from the host's policy: show it to the host's operator, not to the plugin.
/// </summary>
/// <param name="CapabilityId">Capability that was checked.</param>
/// <param name="Allowed">Whether the check is allowed.</param>
/// <param name="Reason">Machine-readable reason, or <see cref="CapabilityDenialReason.None"/> when allowed.</param>
/// <param name="Detail">Operator-facing sentence. The wording is not a stable contract; match on <paramref name="Reason"/>.</param>
/// <param name="Resource">Resource that was checked, or <see langword="null"/> when only the capability id was.</param>
/// <param name="Action">Action that was checked, or <see langword="null"/> when only the capability id was.</param>
public sealed record CapabilityExplanation(
    string CapabilityId,
    bool Allowed,
    CapabilityDenialReason Reason,
    string Detail,
    string? Resource = null,
    string? Action = null);
