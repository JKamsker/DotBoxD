using DotBoxD.Capabilities;
using DotBoxD.Hosting.Capabilities.Storage;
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

    /// <summary>Checks that a directory grant for exactly this root still authorizes writes.</summary>
    public static bool IsWritable(CapabilityBrokerContext context, string root)
        => CapabilityAuthorizer.AuthorizeRequested(context.Policy, context.Session, "file.write").Allowed &&
           StorageWriteGrants.Directories(context.Policy, DateTimeOffset.UtcNow)
               .Contains(root, StringComparer.FromComparison(CapabilityResourcePaths.PathComparison));

    public static CapabilityStorageException NotAuthorized() => new("Storage path is not authorized.");

    /// <summary>Verifies that a pinned root is still the directory that was claimed or locked.</summary>
    public static void EnsureSameRoot(PinnedDirectory scope, string canonical)
    {
        if (!string.Equals(Path.TrimEndingDirectorySeparator(scope.CanonicalPath), canonical, CapabilityResourcePaths.PathComparison))
        {
            throw new CapabilityStorageException("Storage root changed during the operation.");
        }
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

    private sealed class Scope(Action<string>? previous) : IDisposable
    {
        public void Dispose() => BeforeLeafAccessForTests.Value = previous;
    }

    private sealed class LeafScope(Action<string>? previous) : IDisposable
    {
        public void Dispose() => LeafAccessForTests.Value = previous;
    }
}
