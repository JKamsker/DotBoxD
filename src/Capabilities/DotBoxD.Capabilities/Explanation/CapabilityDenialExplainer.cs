using System.Globalization;

namespace DotBoxD.Capabilities;

/// <summary>Repeats the checks of <see cref="CapabilityAuthorizer.Authorize"/> in order and names the first that denies.</summary>
internal static class CapabilityDenialExplainer
{
    private const int MaxListedValues = 5;

    public static CapabilityExplanation Explain(
        CapabilityPolicy policy,
        CapabilitySession? session,
        string capabilityId,
        string? resource,
        string? action,
        DateTimeOffset now)
    {
        var (reason, detail) = CheckSession(policy, session)
            ?? CheckCapability(policy, capabilityId, now)
            ?? (resource is null || action is null
                ? (CapabilityDenialReason.None, DescribeAdmission(policy, capabilityId, now))
                : CheckScope(policy, capabilityId, resource, action, now));
        return new CapabilityExplanation(
            capabilityId, reason == CapabilityDenialReason.None, reason, detail, resource, action);
    }

    private static (CapabilityDenialReason, string)? CheckSession(CapabilityPolicy policy, CapabilitySession? session)
    {
        if (session is null)
        {
            return (CapabilityDenialReason.SessionMissing,
                "The shared capability policy needs a host capability session, and none was supplied.");
        }

        if (!CapabilityAuthorizer.IdentityMatches(policy, session))
        {
            return (CapabilityDenialReason.IdentityMismatch,
                $"The session is for {Describe(session.Identity)}, but the policy is for {Describe(policy.Identity)}.");
        }

        return CapabilityAuthorizer.IsCurrent(policy, session)
            ? null
            : (CapabilityDenialReason.PolicyNotCurrent, DescribeStale(policy, session));
    }

    private static (CapabilityDenialReason, string)? CheckCapability(
        CapabilityPolicy policy,
        string capabilityId,
        DateTimeOffset now)
    {
        if (!CapabilityAuthorizer.IsRequested(policy, capabilityId))
        {
            return (CapabilityDenialReason.NotRequested,
                $"The plugin did not request '{capabilityId}', so the policy cannot authorize it.");
        }

        var matching = Covering(policy, capabilityId).ToArray();
        if (matching.Length == 0)
        {
            return (CapabilityDenialReason.NotGranted,
                $"No grant in policy version {Text(policy.Version)} covers '{capabilityId}'.");
        }

        return matching.Any(grant => grant.IsActive(now))
            ? null
            : (CapabilityDenialReason.GrantExpired,
                $"The grant for '{capabilityId}' expired at {matching.Max(grant => grant.ExpiresAt!.Value).ToString("O", CultureInfo.InvariantCulture)}.");
    }

    private static (CapabilityDenialReason, string) CheckScope(
        CapabilityPolicy policy,
        string capabilityId,
        string resource,
        string action,
        DateTimeOffset now)
    {
        var active = Covering(policy, capabilityId).Where(grant => grant.IsActive(now)).ToArray();
        if (active.Any(grant => grant.Allows(resource, action)))
        {
            return (CapabilityDenialReason.None, "An active grant covers this capability, resource and action.");
        }

        if (string.IsNullOrWhiteSpace(resource))
        {
            return (CapabilityDenialReason.ResourceNotGranted, "The resource is blank, which no grant covers.");
        }

        if (string.IsNullOrWhiteSpace(action))
        {
            return (CapabilityDenialReason.ActionNotGranted, "The action is blank, which no grant covers.");
        }

        var sameResource = active.Where(grant => CapabilityIdentifiers.Matches(grant.Resource, resource)).ToArray();
        return sameResource.Length == 0
            ? (CapabilityDenialReason.ResourceNotGranted,
                $"'{capabilityId}' is granted for {List(active.Select(grant => grant.Resource))}, not for '{resource}'.")
            : (CapabilityDenialReason.ActionNotGranted,
                $"'{capabilityId}' on '{resource}' is granted for {List(sameResource.SelectMany(grant => grant.Actions))}, not for '{action}'.");
    }

    // Admission passes with any covering grant, but a scoped one still denies calls outside its scope.
    private static string DescribeAdmission(CapabilityPolicy policy, string capabilityId, DateTimeOffset now)
    {
        var active = Covering(policy, capabilityId).Where(grant => grant.IsActive(now)).ToArray();
        return active.Any(grant => grant.IsUnscoped)
            ? "An active grant covers this capability for every resource and action."
            : $"An active grant covers this capability for {List(active.Select(grant => grant.Resource))} only; " +
              "calls for another resource or action, or that name no resource, are denied.";
    }

    private static IEnumerable<CapabilityGrant> Covering(CapabilityPolicy policy, string capabilityId)
        => policy.Grants.Where(grant => CapabilityIdentifiers.Matches(grant.Id, capabilityId));

    private static string DescribeStale(CapabilityPolicy policy, CapabilitySession session)
    {
        if (policy.Version != session.PolicyVersion)
        {
            return $"The session was opened against policy version {Text(session.PolicyVersion)}, but the policy is version {Text(policy.Version)}.";
        }

        return policy.Revoked || policy.RevocationToken.IsCancellationRequested ||
            CapabilityRevocationState.IsRevoked(policy) || session.RevocationToken.IsCancellationRequested
            ? "The policy or session was revoked."
            : "The session was opened against another snapshot of this policy version.";
    }

    private static string Describe(PluginIdentity identity) => $"'{identity.Id}' version '{identity.Version}'";

    private static string Text(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static string List(IEnumerable<string> values)
    {
        var distinct = values.Distinct(StringComparer.Ordinal).OrderBy(value => value, StringComparer.Ordinal).ToArray();
        var shown = string.Join(", ", distinct.Take(MaxListedValues).Select(value => $"'{value}'"));
        return distinct.Length <= MaxListedValues ? shown : $"{shown} and {Text(distinct.Length - MaxListedValues)} more";
    }
}
