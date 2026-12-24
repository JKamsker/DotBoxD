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
    /// Returns the path of the writer lock for a directory or file. It includes expired grants, so the
    /// lock does not change when a broader grant expires while an operation holds it.
    /// </summary>
    public static string LockScope(CapabilityPolicy policy, string path, string fallback)
        => Outermost(policy, path) ?? fallback;

    /// <summary>
    /// Returns the directory of a <c>/*</c> resource. Relative, UNC and non-canonical directories can
    /// never match an authorized path, so they are not roots.
    /// </summary>
    private static string? GetDirectory(string resource)
    {
        if (!CapabilityResourcePaths.Normalize(resource).EndsWith("/*", StringComparison.Ordinal) ||
            !CapabilityResourcePaths.TryGetGrantDirectory(resource, out var directory))
        {
            return null;
        }

        if (directory.EndsWith(':'))
        {
            var driveRoot = directory + "/";
            return Path.IsPathFullyQualified(driveRoot) ? Path.GetFullPath(driveRoot) : null;
        }

        return CapabilityStoragePathResolver.TryCanonicalize(directory, out var fullPath) ? fullPath : null;
    }
}
