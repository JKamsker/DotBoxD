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

    /// <summary>Returns the outermost granted directory that contains <paramref name="path"/>, if any.</summary>
    public static string? Outermost(CapabilityPolicy policy, string path, DateTimeOffset? activeAt = null)
        => Directories(policy, activeAt)
            .FirstOrDefault(directory => CapabilityStorageRootRegistry.IsWithinOrEqual(path, directory));

    /// <summary>
    /// Returns the canonical directories to lock for a directory or file, outermost first. They include
    /// expired grants, so the locks do not change when a grant expires while an operation holds them.
    /// </summary>
    /// <param name="policy">Policy whose grants are inspected.</param>
    /// <param name="path">Directory or file that is changed.</param>
    /// <param name="fallback">Directory to lock when no active directory grant covers the path.</param>
    public static IReadOnlyList<string> LockScopes(CapabilityPolicy policy, string path, string fallback)
    {
        var scopes = Directories(policy)
            .Where(directory => CapabilityStorageRootRegistry.IsWithinOrEqual(path, directory));
        if (Outermost(policy, path, DateTimeOffset.UtcNow) is null)
        {
            scopes = scopes.Append(fallback);
        }

        return scopes.Select(CapabilityStorageRoots.Canonicalize)
            .Distinct(StringComparer.FromComparison(CapabilityResourcePaths.PathComparison))
            .OrderBy(static scope => scope.Length)
            .ToArray();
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
