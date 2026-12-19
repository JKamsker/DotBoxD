using DotBoxD.Capabilities;
using DotBoxD.Kernels.Policies;
using DotBoxD.Kernels.Runtime.PinnedFiles;

namespace DotBoxD.Hosting.Capabilities;

/// <summary>
/// Byte and file-count accounting for one quota scope. The scope is walked through pinned directory
/// handles: links, junctions and other non-regular entries are never traversed. They count as one
/// stored file of zero bytes, and brokered operations on them are rejected, so a planted link can
/// neither redirect accounting nor block later writes. Regular files with several hard links are
/// counted at their full size (a conservative over-count that never hides bytes), and brokered reads
/// and writes of them are rejected.
/// </summary>
internal static class CapabilityStorageQuota
{
    private const int MaxDepth = 64;

    public static (long StoredBytes, int StoredFiles) Ensure(
        CapabilityBrokerContext context,
        PinnedDirectory scope,
        PinnedDirectory target,
        string leaf,
        int incomingBytes,
        CancellationToken cancellationToken)
    {
        var stored = Measure(scope, context.Limits.MaxStoredFiles, cancellationToken, removeTemporaries: false);
        var existing = target.Stat(leaf);
        if (existing.Kind is PinnedEntryKind.Directory or PinnedEntryKind.Other)
        {
            throw PinnedDirectory.NotRegular();
        }

        if (existing.Links > 1)
        {
            throw PinnedDirectory.HardLinked();
        }

        var exists = existing.Kind == PinnedEntryKind.File;
        if (!exists && stored.Files >= context.Limits.MaxStoredFiles)
        {
            throw new CapabilityStorageException("Storage file-count quota was exceeded.");
        }

        var nextBytes = checked(stored.Bytes - existing.Length + incomingBytes);
        if (nextBytes > context.Limits.MaxStoredBytes)
        {
            throw new CapabilityStorageException("Storage byte quota was exceeded.");
        }

        return (nextBytes, stored.Files + (exists ? 0 : 1));
    }

    /// <summary>Returns the outermost writable directory grant covering the file, else its parent directory.</summary>
    internal static (string Scope, bool IsDirectoryGrant) GetQuotaScope(CapabilityBrokerContext context, CapabilityStoragePath path)
    {
        var scope = path.Directory;
        var isDirectoryGrant = false;
        // A narrower grant must not create another quota or writer lock inside a granted root.
        var selectedLength = int.MaxValue;
        foreach (var grant in context.Policy.Grants)
        {
            var resource = CapabilityResourcePaths.Normalize(grant.Resource);
            if (!CapabilityPattern.Matches(grant.Id, "file.write") ||
                !resource.EndsWith("/*", StringComparison.Ordinal) ||
                !(grant.Actions.Contains("write") || grant.Actions.Contains("*")) ||
                !CapabilityResourcePaths.Matches(grant.Resource, path.FullPath) ||
                !CapabilityResourcePaths.TryGetGrantDirectory(grant.Resource, out var directory))
            {
                continue;
            }

            // Keep the scope and writer lock stable if a broader grant expires while a write is in
            // flight. Authorization is still checked separately immediately before the file is used.
            if (directory.Length < selectedLength)
            {
                scope = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
                selectedLength = directory.Length;
                isDirectoryGrant = true;
            }
        }

        return (scope, isDirectoryGrant);
    }

    /// <summary>Returns the active grant scope used for quota accounting.</summary>
    internal static (string Scope, bool IsDirectoryGrant) GetAccountingScope(
        CapabilityBrokerContext context, CapabilityStoragePath path)
    {
        var scope = path.Directory;
        var isDirectoryGrant = false;
        var selectedLength = int.MaxValue;
        var now = DateTimeOffset.UtcNow;
        foreach (var grant in context.Policy.Grants)
        {
            var resource = CapabilityResourcePaths.Normalize(grant.Resource);
            if (!grant.IsActive(now) ||
                !CapabilityPattern.Matches(grant.Id, "file.write") ||
                !resource.EndsWith("/*", StringComparison.Ordinal) ||
                !(grant.Actions.Contains("write") || grant.Actions.Contains("*")) ||
                !CapabilityResourcePaths.Matches(grant.Resource, path.FullPath) ||
                !CapabilityResourcePaths.TryGetGrantDirectory(grant.Resource, out var directory))
            {
                continue;
            }

            if (directory.Length < selectedLength)
            {
                scope = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
                selectedLength = directory.Length;
                isDirectoryGrant = true;
            }
        }

        return (scope, isDirectoryGrant);
    }

    /// <summary>Returns the stable lock root covering an active reconciliation root.</summary>
    internal static string GetReconciliationLockScope(CapabilityPolicy policy, string activeRoot)
    {
        var scope = activeRoot;
        foreach (var grant in policy.Grants)
        {
            var resource = CapabilityResourcePaths.Normalize(grant.Resource);
            if (!CapabilityPattern.Matches(grant.Id, "file.write") ||
                !resource.EndsWith("/*", StringComparison.Ordinal) ||
                !(grant.Actions.Contains("write") || grant.Actions.Contains("*")) ||
                !CapabilityResourcePaths.TryGetGrantDirectory(grant.Resource, out var directory) ||
                !CapabilityStorageRootRegistry.IsWithinOrEqual(activeRoot, directory))
            {
                continue;
            }

            if (directory.Length < scope.Length)
            {
                scope = directory;
            }
        }

        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(scope));
    }

    /// <summary>Counts regular files and bytes; optionally removes stale temporary files first.</summary>
    internal static (long Bytes, int Files, int Removed) Measure(
        PinnedDirectory scope, int maxFiles, CancellationToken cancellationToken, bool removeTemporaries)
    {
        long bytes = 0;
        var files = 0;
        var removed = 0;
        Walk(scope, 0);
        return (bytes, files, removed);

        void Walk(PinnedDirectory directory, int depth)
        {
            if (depth > MaxDepth)
            {
                throw new CapabilityStorageException("Storage quota scope is too deep.");
            }

            foreach (var entry in directory.Enumerate())
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (entry.Kind == PinnedEntryKind.Missing)
                {
                    continue; // Removed between listing and inspection.
                }

                if (entry.Kind == PinnedEntryKind.Directory)
                {
                    using var child = directory.OpenChild(entry.Name);
                    Walk(child, depth + 1);
                    continue;
                }

                if (removeTemporaries && entry.Kind == PinnedEntryKind.File &&
                    entry.Name.StartsWith(CapabilityStoragePathResolver.TemporaryPrefix, StringComparison.Ordinal))
                {
                    directory.DeleteFile(entry.Name);
                    removed++;
                    continue;
                }

                files++;
                if (!removeTemporaries && files > maxFiles)
                {
                    throw new CapabilityStorageException("Storage file-count quota was exceeded.");
                }

                bytes = checked(bytes + entry.Length);
            }
        }
    }
}

internal sealed class CapabilityStorageException(string message) : Exception(message);
