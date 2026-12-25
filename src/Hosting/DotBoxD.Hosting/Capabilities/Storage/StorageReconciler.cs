using DotBoxD.Capabilities;
using DotBoxD.Kernels.Runtime.PinnedFiles;

namespace DotBoxD.Hosting.Capabilities.Storage;

/// <summary>Removes stale temporary files from a policy's writable roots and measures them.</summary>
internal static class StorageReconciler
{
    public static async ValueTask<CapabilityStorageReconcileResult> ReconcileAsync(
        CapabilityStorageRootRegistry registry,
        CapabilityBrokerContext context,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        // Every root is authorized, and every outermost root claimed, before the first one is changed.
        var roots = AuthorizedRoots(context);
        ClaimOutermost(registry, context, roots);

        var result = new CapabilityStorageReconcileResult(0, 0, 0);
        var processed = new List<string>(roots.Length);
        var denied = false;
        foreach (var root in roots)
        {
            // Outer roots come first and cover nested ones. A nested root is still processed by itself
            // when the grant of its outer root expired before the outer root was reached.
            if (processed.Exists(outer => CapabilityStorageRootRegistry.IsWithinOrEqual(root, outer)) ||
                !Directory.Exists(root))
            {
                continue;
            }

            var lockKeys = StorageWriteGrants.TreeLockScopes(context.Policy, root);
            using (await StorageWriteLocks.AcquireAsync(lockKeys, cancellationToken).ConfigureAwait(false))
            {
                // The grant may expire or be revoked while another operation holds the lock.
                if (!IsStillWritable(context, root))
                {
                    denied = true;
                    continue;
                }

                var canonical = CapabilityStorageRoots.Claim(registry, context, root);
                using var scope = PinnedDirectory.Pin(root);
                CapabilityStorageRoots.EnsureSameRoot(scope, canonical);
                var measured = CapabilityStorageQuota.Measure(scope, int.MaxValue, cancellationToken, () => EnsureWritable(context, root));
                result = new CapabilityStorageReconcileResult(
                    checked(result.RemovedTemporaryFiles + measured.Removed),
                    checked(result.StoredBytes + measured.Bytes),
                    checked(result.StoredFiles + measured.Files));
                processed.Add(root);
            }
        }

        // A root that lost its grant while waiting was neither cleaned nor measured, so the result is incomplete.
        return denied ? throw CapabilityStorageRoots.NotAuthorized() : result;
    }

    private static void EnsureWritable(CapabilityBrokerContext context, string root)
    {
        if (!IsStillWritable(context, root))
        {
            throw CapabilityStorageRoots.NotAuthorized();
        }
    }

    // A revocation cancels the operation; only an expired grant denies the root.
    private static bool IsStillWritable(CapabilityBrokerContext context, string root)
        => CapabilityStorageRoots.IsWritable(context, root) ||
           (CapabilityAuthorizer.IsCurrent(context.Policy, context.Session)
               ? false
               : throw new OperationCanceledException("Storage authority was revoked during the operation."));

    private static string[] AuthorizedRoots(CapabilityBrokerContext context)
    {
        if (!CapabilityAuthorizer.IsCurrent(context.Policy, context.Session))
        {
            throw CapabilityStorageRoots.NotAuthorized();
        }

        var existing = StorageWriteGrants.Directories(context.Policy).Where(Directory.Exists).ToArray();
        var roots = existing.Where(root => CapabilityStorageRoots.IsWritable(context, root)).ToArray();
        return existing.Length > 0 && roots.Length == 0 ? throw CapabilityStorageRoots.NotAuthorized() : roots;
    }

    // A nested root is only claimed when it is processed by itself, so its claim cannot outlive the outer one.
    private static void ClaimOutermost(
        CapabilityStorageRootRegistry registry, CapabilityBrokerContext context, string[] roots)
    {
        foreach (var root in roots.Where(root => !Array.Exists(roots, outer => outer.Length < root.Length &&
                     CapabilityStorageRootRegistry.IsWithinOrEqual(root, outer))))
        {
            _ = CapabilityStorageRoots.Claim(registry, context, root);
        }
    }
}
