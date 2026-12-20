using System.Collections.Concurrent;
using DotBoxD.Capabilities;
using DotBoxD.Kernels.Runtime.PinnedFiles;

namespace DotBoxD.Hosting.Capabilities.Storage;

internal static class StorageReconciler
{
    public static async ValueTask<CapabilityStorageReconcileResult> ReconcileAsync(
        CapabilityStorageRootRegistry roots,
        CapabilityBrokerContext context,
        ConcurrentDictionary<string, SemaphoreSlim> writeLocks,
        CancellationToken cancellationToken)
    {
        var result = new CapabilityStorageReconcileResult(0, 0, 0);
        foreach (var root in CapabilityStorageRoots.GetWritableRoots(context.Policy))
        {
            if (!Directory.Exists(root))
            {
                continue;
            }

            var canonical = CapabilityStorageRoots.Claim(roots, context, root);
            var writeLock = writeLocks.GetOrAdd(canonical, static _ => new SemaphoreSlim(1, 1));
            await writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                using var scope = PinnedDirectory.Pin(root);
                EnsureSameRoot(scope, canonical);
                var measured = CapabilityStorageQuota.Measure(scope, int.MaxValue, cancellationToken, removeTemporaries: true);
                result = new CapabilityStorageReconcileResult(
                    checked(result.RemovedTemporaryFiles + measured.Removed),
                    checked(result.StoredBytes + measured.Bytes),
                    checked(result.StoredFiles + measured.Files));
            }
            finally
            {
                writeLock.Release();
            }
        }

        return result;
    }

    private static void EnsureSameRoot(PinnedDirectory scope, string canonical)
    {
        if (!string.Equals(Path.TrimEndingDirectorySeparator(scope.CanonicalPath), canonical, CapabilityResourcePaths.PathComparison))
        {
            throw new CapabilityStorageException("Storage root changed during the operation.");
        }
    }
}
