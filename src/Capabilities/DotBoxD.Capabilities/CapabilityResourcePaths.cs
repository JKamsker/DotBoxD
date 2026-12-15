using System.Runtime.InteropServices;

namespace DotBoxD.Capabilities;

/// <summary>
/// File-resource matching shared by every broker and IR binding that authorizes a host path.
/// A grant resource is either an exact absolute file or a directory followed by <c>/*</c>,
/// which covers every descendant. The bare wildcard <c>*</c> never matches a file path.
/// Separators are normalized to <c>/</c> and comparison follows the host filesystem's case rules.
/// </summary>
public static class CapabilityResourcePaths
{
    /// <summary>Case rule used for host paths: case-insensitive on Windows, ordinal elsewhere.</summary>
    public static StringComparison PathComparison { get; } =
        RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /// <summary>Returns <paramref name="path"/> with native separators replaced by <c>/</c>.</summary>
    public static string Normalize(string path)
    {
        if (path is null)
        {
            throw new ArgumentNullException(nameof(path));
        }

        return path.Replace(Path.DirectorySeparatorChar, '/').Replace(Path.AltDirectorySeparatorChar, '/');
    }

    /// <summary>
    /// Returns the directory a grant resource is rooted at: the directory of a <c>/*</c> grant,
    /// or the parent directory of an exact-file grant. Returns false for the bare wildcard.
    /// </summary>
    public static bool TryGetGrantDirectory(string grantResource, out string directory)
    {
        directory = string.Empty;
        if (string.IsNullOrWhiteSpace(grantResource))
        {
            return false;
        }

        var resource = Normalize(grantResource);
        if (resource.EndsWith("/*", StringComparison.Ordinal))
        {
            directory = resource.Substring(0, resource.Length - 2);
            return directory.Length > 0 && !HasDotSegment(directory) && directory.IndexOf('*') < 0;
        }

        var separator = resource.LastIndexOf('/');
        if (separator <= 0 || separator == resource.Length - 1 || resource.IndexOf('*') >= 0 || HasDotSegment(resource))
        {
            return false;
        }

        directory = resource.Substring(0, separator);
        return true;
    }

    /// <summary>Checks whether a file grant resource covers a normalized absolute file path.</summary>
    public static bool Matches(string grantResource, string fullPath)
    {
        if (string.IsNullOrWhiteSpace(grantResource) || string.IsNullOrWhiteSpace(fullPath))
        {
            return false;
        }

        var path = Normalize(fullPath);
        var resource = Normalize(grantResource);
        if (HasDotSegment(path) || path.EndsWith("/", StringComparison.Ordinal) ||
            string.Equals(resource, "*", StringComparison.Ordinal))
        {
            return false;
        }

        return resource.EndsWith("/*", StringComparison.Ordinal)
            ? MatchesDirectory(resource.Substring(0, resource.Length - 1), path)
            : resource.IndexOf('*') < 0 && string.Equals(resource, path, PathComparison);
    }

    private static bool MatchesDirectory(string prefix, string path)
        => prefix.Length > 1 && path.Length > prefix.Length && prefix.IndexOf('*') < 0 &&
           !HasDotSegment(prefix) && path.StartsWith(prefix, PathComparison);

    /// <summary>
    /// Authorizes a file operation: the session must be current, the capability requested and an
    /// active grant with a matching capability ID, file resource and action must exist.
    /// </summary>
    public static CapabilityDecision AuthorizeFile(
        CapabilityPolicy policy,
        CapabilitySession session,
        string capabilityId,
        string fullPath,
        string action,
        DateTimeOffset now)
        => AuthorizeFile(policy, session, capabilityId, fullPath, action, now, out _);

    /// <summary>
    /// Authorizes a file operation and returns the first matching grant so callers can derive the
    /// grant directory used for path validation and quota scoping.
    /// </summary>
    public static CapabilityDecision AuthorizeFile(
        CapabilityPolicy policy,
        CapabilitySession session,
        string capabilityId,
        string fullPath,
        string action,
        DateTimeOffset now,
        out CapabilityGrant? matchedGrant)
    {
        matchedGrant = null;
        var requested = CapabilityAuthorizer.AuthorizeRequested(policy, session, capabilityId);
        if (!requested.Allowed)
        {
            return requested;
        }

        if (!string.IsNullOrWhiteSpace(action))
        {
            foreach (var grant in policy.Grants)
            {
                if (CapabilityIdentifiers.Matches(grant.Id, capabilityId) &&
                    grant.IsActive(now) &&
                    (grant.Actions.Contains("*") || grant.Actions.Contains(action)) &&
                    Matches(grant.Resource, fullPath))
                {
                    matchedGrant = grant;
                    return new CapabilityDecision(true, "granted", session.Identity, session.PolicyVersion);
                }
            }
        }

        return CapabilityDecision.Denied(session, "capability, resource, or action is not granted");
    }

    private static bool HasDotSegment(string normalizedPath)
    {
        foreach (var segment in normalizedPath.Split('/'))
        {
            if (segment is "." or "..")
            {
                return true;
            }
        }

        return false;
    }
}
