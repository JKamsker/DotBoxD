using DotBoxD.Capabilities;
using DotBoxD.Hosting.Capabilities.Storage;

namespace DotBoxD.Hosting.Capabilities;

/// <summary>
/// Byte and file-count accounting for one quota scope. The scope is walked through pinned directory
/// handles: links, junctions and other non-regular entries are never traversed. They count as one
/// stored file of zero bytes, and brokered operations on them are rejected, so a planted link can
/// neither redirect accounting nor block later writes.
/// </summary>
internal static class CapabilityStorageQuota
{
    private const int MaxDepth = 64;

    public static (long StoredBytes, int StoredFiles) Ensure(
        CapabilityBrokerContext context,
        StorageDirectory scope,
        StorageDirectory target,
        string leaf,
        int incomingBytes,
        CancellationToken cancellationToken)
    {
        var stored = Measure(scope, context.Limits.MaxStoredFiles, cancellationToken, removeTemporaries: false);
        var existing = target.Stat(leaf);
        if (existing.Kind is StorageEntryKind.Directory or StorageEntryKind.Other)
        {
            throw StorageDirectory.NotRegular();
        }

        var exists = existing.Kind == StorageEntryKind.File;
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
        var now = DateTimeOffset.UtcNow;
        foreach (var grant in context.Policy.Grants)
        {
            var resource = CapabilityResourcePaths.Normalize(grant.Resource);
            if (!string.Equals(grant.Id, "file.write", StringComparison.Ordinal) ||
                !resource.EndsWith("/*", StringComparison.Ordinal) ||
                !grant.IsActive(now) ||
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

    /// <summary>Counts regular files and bytes; optionally removes stale temporary files first.</summary>
    internal static (long Bytes, int Files, int Removed) Measure(
        StorageDirectory scope, int maxFiles, CancellationToken cancellationToken, bool removeTemporaries)
    {
        long bytes = 0;
        var files = 0;
        var removed = 0;
        Walk(scope, 0);
        return (bytes, files, removed);

        void Walk(StorageDirectory directory, int depth)
        {
            if (depth > MaxDepth)
            {
                throw new CapabilityStorageException("Storage quota scope is too deep.");
            }

            foreach (var entry in directory.Enumerate())
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (entry.Kind == StorageEntryKind.Missing)
                {
                    continue; // Removed between listing and inspection.
                }

                if (entry.Kind == StorageEntryKind.Directory)
                {
                    using var child = directory.OpenChild(entry.Name);
                    Walk(child, depth + 1);
                    continue;
                }

                if (removeTemporaries && entry.Kind == StorageEntryKind.File &&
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
