using DotBoxD.Capabilities;
using DotBoxD.Kernels.Policies;

namespace DotBoxD.Hosting.Capabilities.Storage;

/// <summary>
/// Selects the directory grants of a policy that authorize brokered writes. Quota scopes, writer locks
/// and reconciliation all use this selection, so they agree with write authorization.
/// </summary>
internal static class StorageWriteGrants
{
    private const string Capability = "file.write";
    private const string Action = "write";

    /// <summary>Returns the distinct granted directories, outermost first.</summary>
    /// <param name="policy">Policy whose grants are inspected.</param>
    /// <param name="activeAt">Only includes grants active at this time; null also includes expired grants.</param>
    public static IReadOnlyList<string> Directories(CapabilityPolicy policy, DateTimeOffset? activeAt = null)
        => policy.Grants
            .Where(grant => CapabilityPattern.Matches(grant.Id, Capability) &&
                (activeAt is not { } now || grant.IsActive(now)) &&
                (grant.Actions.Contains(Action) || grant.Actions.Contains("*")))
            .Select(grant => GetDirectory(grant.Resource))
            .OfType<string>()
            .Distinct(StringComparer.FromComparison(CapabilityResourcePaths.PathComparison))
            .OrderBy(static directory => directory.Length)
            .ToArray();

    /// <summary>
    /// Returns the outermost granted directory that is or contains <paramref name="directory"/>, if any.
    /// Pass a file's directory, not the file: a grant for the entries below a path does not cover the path itself.
    /// </summary>
    public static string? Outermost(CapabilityPolicy policy, string directory, DateTimeOffset? activeAt = null)
        => Directories(policy, activeAt)
            .FirstOrDefault(granted => CapabilityStorageRootRegistry.IsWithinOrEqual(directory, granted));

    /// <summary>
    /// Returns the canonical directories to lock for a changed directory, outermost first. They include
    /// expired grants, so the locks do not change when a grant expires while an operation holds them.
    /// They always include the directory itself, which is the quota scope without an active directory grant.
    /// </summary>
    public static IReadOnlyList<string> LockScopes(CapabilityPolicy policy, string directory)
        => LockOrder(CoveringScopes(policy, directory));

    /// <summary>
    /// Returns the locks for a change to a whole directory tree: those of the directory and those of
    /// every granted directory below it, where a policy without the outer grant may be writing.
    /// </summary>
    public static IReadOnlyList<string> TreeLockScopes(CapabilityPolicy policy, string directory)
        => LockOrder(CoveringScopes(policy, directory).Concat(Directories(policy)
            .Where(granted => CapabilityStorageRootRegistry.IsWithinOrEqual(granted, directory))
            .Select(CanonicalizeOrKeep)));

    private static IEnumerable<string> CoveringScopes(CapabilityPolicy policy, string directory)
        => Directories(policy)
            .Where(granted => CapabilityStorageRootRegistry.IsWithinOrEqual(directory, granted))
            .Append(directory)
            .Select(CapabilityStorageRoots.Canonicalize);

    // One order for all callers, so that operations with overlapping locks cannot deadlock.
    private static IReadOnlyList<string> LockOrder(IEnumerable<string> scopes)
    {
        var comparer = StringComparer.FromComparison(CapabilityResourcePaths.PathComparison);
        return scopes.Distinct(comparer).OrderBy(static scope => scope.Length).ThenBy(static scope => scope, comparer).ToArray();
    }

    // A missing directory can be created while the caller waits for the other locks. It then has this path
    // as its canonical path, because pinning rejects links.
    private static string CanonicalizeOrKeep(string directory)
    {
        try
        {
            return CapabilityStorageRoots.Canonicalize(directory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CapabilityStorageException)
        {
            return directory;
        }
    }

    /// <summary>
    /// Returns the directory of a <c>/*</c> resource. Relative, UNC and non-canonical directories can
    /// never match an authorized path, and a volume root can never be pinned, so they are not roots.
    /// </summary>
    private static string? GetDirectory(string resource)
    {
        if (!CapabilityResourcePaths.Normalize(resource).EndsWith("/*", StringComparison.Ordinal) ||
            !CapabilityResourcePaths.TryGetGrantDirectory(resource, out var directory))
        {
            return null;
        }

        return CapabilityStoragePathResolver.TryCanonicalize(directory, out var fullPath) ? fullPath : null;
    }
}
