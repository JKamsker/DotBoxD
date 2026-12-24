using System.Net;
using DotBoxD.Capabilities;

namespace DotBoxD.Hosting.Http;

internal static class CapabilityHttpBrokerPolicy
{
    internal const string CapabilityId = "net.http.get";
    internal const string IpLiteralCapabilityId = "net.http.get.ipLiteral";
    internal const string PrivateNetworkCapabilityId = "net.http.get.privateNetwork";

    /// <summary>Checks a grant whose resource canonicalizes to the request's authority.</summary>
    public static bool Granted(CapabilityPolicy policy, CapabilitySession session, string id, Uri uri)
    {
        var now = DateTimeOffset.UtcNow;
        return SafeHttpAuthority.TryFromRequest(uri, out var request) &&
            CapabilityAuthorizer.AuthorizeRequested(policy, session, id).Allowed &&
            policy.Grants.Any(grant => MatchesCapability(grant.Id, id) &&
                grant.IsActive(now) &&
                (grant.Actions.Contains("*", StringComparer.Ordinal) ||
                 grant.Actions.Contains("get", StringComparer.Ordinal)) &&
                SafeHttpAuthority.TryParseGrant(grant.Resource, out var allowed) &&
                allowed.Covers(request, uri));
    }

    private static bool MatchesCapability(string grantId, string capabilityId)
        => string.Equals(grantId, "*", StringComparison.Ordinal) ||
           string.Equals(grantId, capabilityId, StringComparison.Ordinal) ||
           ((grantId.EndsWith(".*", StringComparison.Ordinal) ||
             grantId.EndsWith("/*", StringComparison.Ordinal)) &&
            capabilityId.StartsWith(grantId[..^1], StringComparison.Ordinal));

    public static void EnsureCapability(CapabilityBrokerContext context, Uri uri)
    {
        if (!Granted(context.Policy, context.Session, CapabilityId, uri))
        {
            throw new CapabilityHttpException("HTTPS authority is not granted.");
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
