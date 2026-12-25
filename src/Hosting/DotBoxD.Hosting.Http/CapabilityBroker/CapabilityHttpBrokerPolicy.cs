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

        var matching = policy.Grants.Where(grant => Covers(grant, id, request, uri, now)).ToArray();
        if (matching.Length == 0)
        {
            return CapabilityDecision.Denied(session, "capability, resource, or action is not granted");
        }

        // Access lasts as long as any matching grant does; a grant without an expiry never ends it.
        var expiresAt = Array.Exists(matching, static grant => grant.ExpiresAt is null)
            ? null
            : matching.Max(static grant => grant.ExpiresAt);
        return new CapabilityDecision(true, "granted", session.Identity, session.PolicyVersion) { ExpiresAt = expiresAt };
    }

    private static bool Covers(DotBoxD.Capabilities.CapabilityGrant grant, string id, SafeHttpAuthority request, Uri uri, DateTimeOffset now)
        => CapabilityPattern.Matches(grant.Id, id) &&
           grant.IsActive(now) &&
           (grant.Actions.Contains("*", StringComparer.Ordinal) || grant.Actions.Contains("get", StringComparer.Ordinal)) &&
           SafeHttpAuthority.TryParseGrant(grant.Resource, out var allowed) &&
           allowed.Covers(request, uri);

    public static void EnsureCapability(CapabilityBrokerContext context, Uri uri)
    {
        if (!Granted(context.Policy, context.Session, CapabilityId, uri))
        {
            throw NotGranted();
        }
    }

    public static CapabilityHttpException NotGranted() => new("HTTPS authority is not granted.");

    /// <summary>
    /// Checks every capability a request to the resolved addresses needs. <paramref name="expiresAt"/>
    /// is the earliest time one of them ends, or null when none expires.
    /// </summary>
    public static bool IsRequestGranted(
        CapabilityBrokerContext context, Uri uri, IReadOnlyList<IPAddress> addresses, out DateTimeOffset? expiresAt)
    {
        var required = new List<string> { CapabilityId };
        if (IPAddress.TryParse(uri.IdnHost, out _))
        {
            required.Add(IpLiteralCapabilityId);
        }

        if (addresses.Any(SafeIpAddressClassifier.IsNonGlobal))
        {
            required.Add(PrivateNetworkCapabilityId);
        }

        var decisions = required.ConvertAll(id => Authorize(context.Policy, context.Session, id, uri));
        expiresAt = decisions.Min(static decision => decision.ExpiresAt);
        return decisions.TrueForAll(static decision => decision.Allowed);
    }

    public static void ScheduleExpiry(DateTimeOffset? end, CancellationTokenSource cancellation)
    {
        if (end is not { } expiresAt)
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

    /// <summary>Ends a request that was sent while granted. It is audited as revoked or expired, not denied.</summary>
    public static void ThrowIfEnded(
        CapabilityBrokerContext context, Uri uri, IReadOnlyList<IPAddress> addresses, CancellationTokenSource expiry)
    {
        if (!IsRequestGranted(context, uri, addresses, out _))
        {
            expiry.Cancel();
            throw new OperationCanceledException(expiry.Token);
        }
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
