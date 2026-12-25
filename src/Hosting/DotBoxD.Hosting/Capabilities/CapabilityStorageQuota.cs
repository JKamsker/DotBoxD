using DotBoxD.Capabilities;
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
        var stored = Measure(scope, context.Limits.MaxStoredFiles, cancellationToken);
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

    /// <summary>
    /// Counts regular files and bytes. With <paramref name="authorizeRemoval"/>, which runs before each
    /// deletion, stale temporary files are removed instead of counted.
    /// </summary>
    internal static (long Bytes, int Files, int Removed) Measure(
        PinnedDirectory scope, int maxFiles, CancellationToken cancellationToken, Action? authorizeRemoval = null)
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

                if (authorizeRemoval is not null && entry.Kind == PinnedEntryKind.File &&
                    entry.Name.StartsWith(CapabilityStoragePathResolver.TemporaryPrefix, StringComparison.Ordinal))
                {
                    authorizeRemoval();
                    directory.DeleteFile(entry.Name);
                    removed++;
                    continue;
                }

                files++;
                if (authorizeRemoval is null && files > maxFiles)
                {
                    throw new CapabilityStorageException("Storage file-count quota was exceeded.");
                }

                bytes = checked(bytes + entry.Length);
            }
        }
    }
}

internal sealed class CapabilityStorageException(string message) : Exception(message);
