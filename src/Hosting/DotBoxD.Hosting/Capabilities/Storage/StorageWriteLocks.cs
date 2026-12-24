using System.Collections.Concurrent;
using DotBoxD.Capabilities;

namespace DotBoxD.Hosting.Capabilities.Storage;

/// <summary>
/// Process-wide writer locks. Quota calculation and commit are one operation across broker instances.
/// An operation locks every granted directory that covers its target, including expired grants. Two
/// policies of one plugin therefore share a lock whenever they share a covering directory, even when
/// only one of them also has a broader or expired grant.
/// </summary>
internal static class StorageWriteLocks
{
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> Locks =
        new(StringComparer.FromComparison(CapabilityResourcePaths.PathComparison));

    /// <summary>Locks the canonical directories, which must be ordered outermost first.</summary>
    public static async ValueTask<Lease> AcquireAsync(IReadOnlyList<string> directories, CancellationToken cancellationToken)
    {
        // All directories cover one target, so they form a chain and every caller uses the same order.
        var held = new Stack<SemaphoreSlim>(directories.Count);
        try
        {
            foreach (var directory in directories)
            {
                var gate = Locks.GetOrAdd(directory, static _ => new SemaphoreSlim(1, 1));
                await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
                held.Push(gate);
            }
        }
        catch
        {
            Release(held);
            throw;
        }

        return new Lease(held);
    }

    private static void Release(Stack<SemaphoreSlim> held)
    {
        while (held.TryPop(out var gate))
        {
            gate.Release();
        }
    }

    internal sealed class Lease(Stack<SemaphoreSlim> held) : IDisposable
    {
        public void Dispose() => Release(held);
    }
}
