using System.Collections.Concurrent;
using DotBoxD.Capabilities;
using DotBoxD.Kernels.Runtime.PinnedFiles;

namespace DotBoxD.Hosting.Capabilities.Storage;

/// <summary>Removes stale temporary files from a policy's writable roots and measures them.</summary>
internal static class StorageReconciler
{
    public static async ValueTask<CapabilityStorageReconcileResult> ReconcileAsync(
        CapabilityStorageRootRegistry registry,
        CapabilityBrokerContext context,
        ConcurrentDictionary<string, SemaphoreSlim> writeLocks,
        CancellationToken cancellationToken)
    {
        // Every root is authorized and claimed before the first one is changed.
        var existing = StorageWriteGrants.Directories(context.Policy).Where(Directory.Exists).ToArray();
        var roots = existing
            .Where(root => CapabilityStorageRoots.IsWritable(context, root))
            .Select(root => (Path: root, Canonical: CapabilityStorageRoots.Claim(registry, context, root)))
            .ToArray();
        if (existing.Length > 0 && roots.Length == 0)
        {
            throw CapabilityStorageRoots.NotAuthorized();
        }

        var result = new CapabilityStorageReconcileResult(0, 0, 0);
        var processed = new List<string>(roots.Length);
        var denied = false;
        foreach (var (root, canonical) in roots)
        {
            // Outer roots come first and cover nested ones. A nested root is still processed by itself
            // when the grant of its outer root expired before the outer root was reached.
            if (processed.Exists(outer => CapabilityStorageRootRegistry.IsWithinOrEqual(canonical, outer)) ||
                !Directory.Exists(root))
            {
                continue;
            }

            var lockKey = CapabilityStorageRoots.Canonicalize(StorageWriteGrants.LockScope(context.Policy, root, root));
            var writeLock = writeLocks.GetOrAdd(lockKey, static _ => new SemaphoreSlim(1, 1));
            await writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                // The grant may expire or be revoked while another operation holds the lock.
                if (!CapabilityStorageRoots.IsWritable(context, root))
                {
                    denied = true;
                    continue;
                }

                using var scope = PinnedDirectory.Pin(root);
                CapabilityStorageRoots.EnsureSameRoot(scope, canonical);
                var measured = CapabilityStorageQuota.Measure(scope, int.MaxValue, cancellationToken, removeTemporaries: true);
                result = new CapabilityStorageReconcileResult(
                    checked(result.RemovedTemporaryFiles + measured.Removed),
                    checked(result.StoredBytes + measured.Bytes),
                    checked(result.StoredFiles + measured.Files));
                processed.Add(canonical);
            }
            finally
            {
                writeLock.Release();
            }
        }

        // Without a measured root there is no usage to report; do not publish it as zero.
        return denied && processed.Count == 0 ? throw CapabilityStorageRoots.NotAuthorized() : result;
    }
}
