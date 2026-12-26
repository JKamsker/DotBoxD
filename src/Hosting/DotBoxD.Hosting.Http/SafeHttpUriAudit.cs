namespace DotBoxD.Hosting.Http;

internal static class SafeHttpUriAudit
{
    public static string Sanitize(string value)
        => Uri.TryCreate(value, UriKind.Absolute, out var uri)
            ? $"{uri.Scheme}://{AuditAuthority(uri)}{SafePath(uri)}"
            : "invalid-uri";

    /// <summary>Canonical authority for audit text; see <see cref="SafeHttpAuthority"/>.</summary>
    public static string AuditAuthority(Uri uri)
        => SafeHttpAuthority.TryFromRequest(uri, out var authority) ? authority.ToString() : "[invalid]";

    public static bool MatchesAllowedAuthority(string allowed, Uri uri)
        => SafeHttpAuthority.Matches(allowed, uri);

    public static bool MatchesAllowedAuthority(SafeHttpAllowedAuthorityIndex allowedAuthorities, Uri uri)
        => allowedAuthorities.Contains(uri);

    public static bool MatchesAllowedAuthority(IReadOnlySet<string> allowedHosts, Uri uri)
        => allowedHosts.Any(allowed => SafeHttpAuthority.Matches(allowed, uri));

    public static bool SameUri(Uri left, Uri right)
        => ReferenceEquals(left, right) ||
           StringComparer.OrdinalIgnoreCase.Equals(left.Scheme, right.Scheme) &&
           SameAuthority(left, right) &&
           StringComparer.Ordinal.Equals(left.PathAndQuery, right.PathAndQuery);

    private static bool SameAuthority(Uri left, Uri right)
        => left.Port == right.Port &&
           SafeHttpAuthority.TryFromRequest(left, out var leftAuthority) &&
           SafeHttpAuthority.TryFromRequest(right, out var rightAuthority) &&
           string.Equals(leftAuthority.Host, rightAuthority.Host, StringComparison.Ordinal);

    // Unescaping can produce spaces and control characters. The host refuses audit text that SanitizeAndRedact
    // would still change, so both passes have to run here.
    private static string SafePath(Uri uri)
        => AuditTextSanitizer.SanitizeAndRedact(
            AuditTextSanitizer.RedactPathSegments(Uri.UnescapeDataString(uri.AbsolutePath)));
}
