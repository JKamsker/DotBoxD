using System.Net;
using DotBoxD.Capabilities;

namespace DotBoxD.Hosting.Http;

internal static class CapabilityHttpBrokerPolicy
{
    internal const string CapabilityId = "net.http.get";
    internal const string IpLiteralCapabilityId = "net.http.get.ipLiteral";
    internal const string PrivateNetworkCapabilityId = "net.http.get.privateNetwork";

    public static bool Granted(CapabilityPolicy policy, CapabilitySession session, string id, string authority)
    {
        var now = DateTimeOffset.UtcNow;
        return CapabilityAuthorizer.AuthorizeRequested(policy, session, id).Allowed &&
            policy.Grants.Any(grant => string.Equals(grant.Id, id, StringComparison.Ordinal) &&
                string.Equals(grant.Resource, authority, StringComparison.OrdinalIgnoreCase) &&
                grant.IsActive(now) &&
                (grant.Actions.Contains("*", StringComparer.Ordinal) ||
                 grant.Actions.Contains("get", StringComparer.Ordinal)));
    }

    public static void EnsureCapability(CapabilityBrokerContext context, string resource)
    {
        if (!Granted(context.Policy, context.Session, CapabilityId, resource))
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
            new SafeHttpAllowedAuthorityIndex([uri.Authority]),
            limits.MaxBytesWritten, limits.MaxBytesRead, limits.EffectiveOperationTimeout,
            Granted(context.Policy, context.Session, IpLiteralCapabilityId, uri.Authority),
            Granted(context.Policy, context.Session, PrivateNetworkCapabilityId, uri.Authority));
        return SafeHttpDnsResolution.ResolveAsync(options, uri.IdnHost, null, cancellationToken);
    }
}

internal sealed class CapabilityHttpException(string message) : Exception(message);
