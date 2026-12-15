using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace DotBoxD.Hosting.Http;

/// <summary>
/// Canonical HTTP authority shared by the capability broker and the safe HTTP bindings. Grants and
/// requests are canonicalized the same way: the host is the lower-case IDNA ASCII form that DNS
/// resolution actually uses (so Unicode and punycode spellings of one name are equal and characters
/// UTS-46 folds, such as the long s, map to the same name while distinct names stay distinct),
/// IPv4 and IPv6 literals use the URI parser's canonical text, bracketed IPv6 keeps its brackets,
/// fully qualified names with a trailing dot are rejected, and a port equal to the request scheme's
/// default matches a grant without a port.
/// </summary>
/// <param name="Host">Canonical host.</param>
/// <param name="Port">Explicit port, or null for the request scheme's default port.</param>
internal readonly record struct SafeHttpAuthority(string Host, int? Port)
{
    private static readonly char[] ForbiddenGrantCharacters = ['/', '\\', '?', '#', '@', ',', '%'];

    /// <summary>Parses an administrator grant such as <c>example.com</c>, <c>example.com:8443</c> or <c>[::1]:443</c>.</summary>
    public static bool TryParseGrant(string? value, out SafeHttpAuthority authority)
    {
        authority = default;
        if (!IsAuthorityText(value) || !TryCreateAuthorityUri(value, out var uri) || !TryCanonicalHost(uri, out var host))
        {
            return false;
        }

        authority = new SafeHttpAuthority(host, HasExplicitPort(value) ? uri.Port : null);
        return true;
    }

    private static bool IsAuthorityText([NotNullWhen(true)] string? value)
        => !string.IsNullOrWhiteSpace(value) && value.IndexOfAny(ForbiddenGrantCharacters) < 0 &&
           !value.Any(char.IsWhiteSpace) && !value.Any(char.IsControl);

    private static bool TryCreateAuthorityUri(string value, [NotNullWhen(true)] out Uri? uri)
        => Uri.TryCreate($"https://{value}/", UriKind.Absolute, out uri) &&
           string.IsNullOrEmpty(uri.UserInfo) && uri.AbsolutePath == "/" &&
           string.IsNullOrEmpty(uri.Query) && string.IsNullOrEmpty(uri.Fragment);

    /// <summary>Returns the canonical authority of an absolute request URI without user information.</summary>
    public static bool TryFromRequest(Uri uri, out SafeHttpAuthority authority)
    {
        authority = default;
        if (!uri.IsAbsoluteUri || !string.IsNullOrEmpty(uri.UserInfo) || !TryCanonicalHost(uri, out var host))
        {
            return false;
        }

        authority = new SafeHttpAuthority(host, uri.IsDefaultPort ? null : uri.Port);
        return true;
    }

    /// <summary>Checks a grant against a request authority produced by <see cref="TryFromRequest"/> for <paramref name="uri"/>.</summary>
    public bool Covers(SafeHttpAuthority request, Uri uri)
        => string.Equals(Host, request.Host, StringComparison.Ordinal) &&
           (Port is not { } port ? uri.IsDefaultPort : port == uri.Port);

    /// <summary>Checks a raw grant against a request URI.</summary>
    public static bool Matches(string? grant, Uri uri)
        => TryParseGrant(grant, out var allowed) && TryFromRequest(uri, out var request) && allowed.Covers(request, uri);

    public override string ToString()
        => Port is { } port ? string.Create(CultureInfo.InvariantCulture, $"{Host}:{port}") : Host;

    private static bool TryCanonicalHost(Uri uri, out string host)
    {
        host = uri.HostNameType switch
        {
            UriHostNameType.IPv4 or UriHostNameType.IPv6 => uri.Host,
            UriHostNameType.Dns or UriHostNameType.Basic => uri.IdnHost.ToLowerInvariant(),
            _ => string.Empty
        };
        return host.Length > 0 && !host.EndsWith('.');
    }

    private static bool HasExplicitPort(string value)
        => value.StartsWith('[')
            ? value.Contains("]:", StringComparison.Ordinal)
            : value.Contains(':', StringComparison.Ordinal);
}
