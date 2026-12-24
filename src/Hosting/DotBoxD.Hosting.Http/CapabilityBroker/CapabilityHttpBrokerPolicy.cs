using System.Net;
using DotBoxD.Capabilities;
using DotBoxD.Kernels.Policies;

namespace DotBoxD.Hosting.Http;

internal static class CapabilityHttpBrokerPolicy
{
    internal const string CapabilityId = "net.http.get";
    internal const string IpLiteralCapabilityId = "net.http.get.ipLiteral";
    internal const string PrivateNetworkCapabilityId = "net.http.get.privateNetwork";

    /// <summary>Checks a grant whose resource canonicalizes to the request's authority.</summary>
    public static bool Granted(CapabilityPolicy policy, CapabilitySession session, string id, Uri uri)
        => Authorize(policy, session, id, uri).Allowed;

    public static CapabilityDecision Authorize(
        CapabilityPolicy policy, CapabilitySession session, string id, Uri uri)
    {
        var requested = CapabilityAuthorizer.AuthorizeRequested(policy, session, id);
        if (!requested.Allowed)
        {
            return requested;
        }

        var now = DateTimeOffset.UtcNow;
        if (!SafeHttpAuthority.TryFromRequest(uri, out var request))
        {
            return CapabilityDecision.Denied(session, "HTTP authority is invalid");
        }

        var matched = false;
        DateTimeOffset? expiresAt = null;
        foreach (var grant in policy.Grants)
        {
            if (!CapabilityPattern.Matches(grant.Id, id) ||
                !grant.IsActive(now) ||
                (!grant.Actions.Contains("*", StringComparer.Ordinal) &&
                 !grant.Actions.Contains("get", StringComparer.Ordinal)) ||
                !SafeHttpAuthority.TryParseGrant(grant.Resource, out var allowed) ||
                !allowed.Covers(request, uri))
            {
                continue;
            }

            matched = true;
            if (grant.ExpiresAt is null)
            {
                expiresAt = null;
                break;
            }

            if (expiresAt is null || grant.ExpiresAt > expiresAt)
            {
                expiresAt = grant.ExpiresAt;
            }
        }

        return matched
            ? new CapabilityDecision(true, "granted", session.Identity, session.PolicyVersion) { ExpiresAt = expiresAt }
            : CapabilityDecision.Denied(session, "capability, resource, or action is not granted");
    }

    public static CapabilityDecision EnsureCapability(CapabilityBrokerContext context, Uri uri)
    {
        var decision = Authorize(context.Policy, context.Session, CapabilityId, uri);
        if (!decision.Allowed)
        {
            throw new CapabilityHttpException("HTTPS authority is not granted.");
        }

        return decision;
    }

    public static void ScheduleExpiry(CapabilityDecision decision, CancellationTokenSource cancellation)
    {
        if (decision.ExpiresAt is not { } expiresAt)
        {
            return;
        }

        var remaining = expiresAt - DateTimeOffset.UtcNow;
        if (remaining <= TimeSpan.Zero)
        {
            cancellation.Cancel();
            return;
        }

        var maxDelay = TimeSpan.FromMilliseconds(int.MaxValue);
        cancellation.CancelAfter(remaining < maxDelay ? remaining : maxDelay);
    }

    public static void EnsureSuccessfulResponse(HttpResponseMessage response, Uri requestedUri)
    {
        if (response.IsSuccessStatusCode &&
            response.Headers.Location is null &&
            (response.RequestMessage?.RequestUri is not { } finalUri || SafeHttpUriAudit.SameUri(requestedUri, finalUri)))
        {
            return;
        }

        throw new CapabilityHttpException("HTTP response was not a successful non-redirect response.");
    }

    public static ValueTask<IReadOnlyList<IPAddress>> ResolveAddressesAsync(
        Uri uri, CapabilityBrokerContext context, CancellationToken cancellationToken)
    {
        var limits = context.Limits;
        var options = new SafeHttpGrantOptions(
            new HashSet<string>(StringComparer.Ordinal) { "https" },
            new SafeHttpAllowedAuthorityIndex([SafeHttpUriAudit.AuditAuthority(uri)]),
            limits.MaxBytesWritten, limits.MaxBytesRead, limits.EffectiveOperationTimeout,
            Granted(context.Policy, context.Session, IpLiteralCapabilityId, uri),
            Granted(context.Policy, context.Session, PrivateNetworkCapabilityId, uri));
        return SafeHttpDnsResolution.ResolveAsync(options, uri.IdnHost, null, cancellationToken);
    }
}

internal sealed class CapabilityHttpException(string message) : Exception(message);
