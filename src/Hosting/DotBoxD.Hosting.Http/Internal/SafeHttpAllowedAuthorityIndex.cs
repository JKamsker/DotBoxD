namespace DotBoxD.Hosting.Http;

/// <summary>Set of canonical granted authorities; grants that cannot be canonicalized never match.</summary>
internal sealed class SafeHttpAllowedAuthorityIndex
{
    private readonly HashSet<SafeHttpAuthority> _authorities = [];

    public SafeHttpAllowedAuthorityIndex(IEnumerable<string> authorities)
    {
        foreach (var authority in authorities)
        {
            if (SafeHttpAuthority.TryParseGrant(authority, out var parsed))
            {
                _authorities.Add(parsed);
            }
        }
    }

    public bool Contains(Uri uri)
        => SafeHttpAuthority.TryFromRequest(uri, out var request) &&
           (_authorities.Contains(request with { Port = uri.Port }) ||
            (uri.IsDefaultPort && _authorities.Contains(request with { Port = null })));
}
