using DotBoxD.Capabilities;
using DotBoxD.Kernels.Runtime.PinnedFiles;

namespace DotBoxD.Hosting.Capabilities;

/// <summary>Applies private-root ownership to one authorized storage path.</summary>
internal static class CapabilityStorageRoots
{
    private static readonly AsyncLocal<Action<string>?> BeforeLeafAccessForTests = new();
    private static readonly AsyncLocal<Action<string>?> LeafAccessForTests = new();

    /// <summary>Test hook invoked with the target directory after pinning and before the leaf is opened.</summary>
    internal static IDisposable UseBeforeLeafAccessForTests(Action<string> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        var previous = BeforeLeafAccessForTests.Value;
        BeforeLeafAccessForTests.Value = action;
        return new Scope(previous);
    }

    internal static void BeforeLeafAccess(string directory) => BeforeLeafAccessForTests.Value?.Invoke(directory);

    /// <summary>Test hook invoked at each pinned leaf operation.</summary>
    internal static IDisposable UseLeafAccessForTests(Action<string> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        var previous = LeafAccessForTests.Value;
        LeafAccessForTests.Value = action;
        return new LeafScope(previous);
    }

    internal static void RecordLeafAccessForTests(string operation) => LeafAccessForTests.Value?.Invoke(operation);

    /// <summary>Claims the directory of a directory grant as a private root of the plugin.</summary>
    public static string? ClaimGrantRoot(
        CapabilityStorageRootRegistry registry, CapabilityBrokerContext context, CapabilityStoragePath path)
        => path.IsDirectoryGrant ? Claim(registry, context, path.GrantDirectory) : null;

    /// <summary>Claims a directory as a private root of the plugin and returns its canonical path.</summary>
    public static string Claim(CapabilityStorageRootRegistry registry, CapabilityBrokerContext context, string directory)
    {
        var canonical = Canonicalize(directory);
        return registry.Claim(context.Session.Identity.Id, canonical)
            ? canonical
            : throw new CapabilityStorageException("Storage root belongs to another plugin.");
    }

    public static string Canonicalize(string directory)
    {
        try
        {
            return CapabilityStorageRootRegistry.Canonicalize(directory);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            throw new CapabilityStorageException("Storage directory is unavailable.");
        }
    }

    /// <summary>
    /// Verifies that a pinned directory lies inside the claimed root of a directory grant, or for an
    /// exact-file grant that it is not inside another plugin's root (and, for writes, contains none).
    /// </summary>
    public static void EnsureOwned(
        CapabilityStorageRootRegistry registry,
        CapabilityBrokerContext context,
        PinnedDirectory directory,
        string? claimedRoot,
        bool write)
    {
        var canonical = Path.TrimEndingDirectorySeparator(directory.CanonicalPath);
        var owned = claimedRoot is null
            ? !registry.IsForeign(context.Session.Identity.Id, canonical, includeContained: write)
            : CapabilityStorageRootRegistry.IsWithinOrEqual(canonical, claimedRoot);
        if (!owned)
        {
            throw new CapabilityStorageException("Storage path is outside the plugin's private root.");
        }
    }

    /// <summary>Collects the outermost writable directory grant roots of a policy.</summary>
    public static IReadOnlyList<string> GetWritableRoots(CapabilityPolicy policy)
    {
        var roots = policy.Grants
            .Where(grant => string.Equals(grant.Id, "file.write", StringComparison.Ordinal) &&
                CapabilityResourcePaths.Normalize(grant.Resource).EndsWith("/*", StringComparison.Ordinal) &&
                (grant.Actions.Contains("write") || grant.Actions.Contains("*")))
            .Select(grant => CapabilityResourcePaths.TryGetGrantDirectory(grant.Resource, out var directory) ? directory : null)
            .OfType<string>()
            .Distinct(StringComparer.FromComparison(CapabilityResourcePaths.PathComparison))
            .ToArray();
        return roots
            .Where(root => !roots.Any(other => !ReferenceEquals(other, root) &&
                CapabilityStorageRootRegistry.IsWithinOrEqual(root, other)))
            .Select(root => Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)))
            .ToArray();
    }

    private sealed class Scope(Action<string>? previous) : IDisposable
    {
        public void Dispose() => BeforeLeafAccessForTests.Value = previous;
    }

    private sealed class LeafScope(Action<string>? previous) : IDisposable
    {
        public void Dispose() => LeafAccessForTests.Value = previous;
    }
}
