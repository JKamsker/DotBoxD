using DotBoxD.Capabilities;

namespace DotBoxD.Hosting.Capabilities.Storage;

/// <summary>
/// Process-wide writer locks. Quota calculation and commit are one operation across broker instances.
/// An operation locks every granted directory that covers its target, including expired grants. Two
/// policies of one plugin therefore share a lock whenever they share a covering directory, even when
/// only one of them also has a broader or expired grant. A lock exists only while it is held or awaited.
/// </summary>
internal static class StorageWriteLocks
{
    private static readonly Dictionary<string, Entry> Locks =
        new(StringComparer.FromComparison(CapabilityResourcePaths.PathComparison));

    /// <summary>Whether the directory is locked or waited for.</summary>
    internal static bool IsTracked(string directory)
    {
        lock (Locks)
        {
            return Locks.ContainsKey(directory);
        }
    }

    /// <summary>Locks the canonical directories, which must be ordered outermost first.</summary>
    public static async ValueTask<Lease> AcquireAsync(IReadOnlyList<string> directories, CancellationToken cancellationToken)
    {
        // All directories cover one target, so they form a chain and every caller uses the same order.
        var lease = new Lease();
        try
        {
            foreach (var directory in directories)
            {
                await lease.AddAsync(directory, cancellationToken).ConfigureAwait(false);
            }
        }
        catch
        {
            lease.Dispose();
            throw;
        }

        return lease;
    }

    private static Entry Reference(string directory)
    {
        lock (Locks)
        {
            if (!Locks.TryGetValue(directory, out var entry))
            {
                entry = new Entry();
                Locks.Add(directory, entry);
            }

            entry.References++;
            return entry;
        }
    }

    private static void Dereference(string directory, Entry entry)
    {
        lock (Locks)
        {
            if (--entry.References == 0)
            {
                Locks.Remove(directory);
            }
        }
    }

    private sealed class Entry
    {
        public SemaphoreSlim Gate { get; } = new(1, 1);

        public int References { get; set; }
    }

    internal sealed class Lease : IDisposable
    {
        private readonly Stack<(string Directory, Entry Entry)> _held = new();

        internal async ValueTask AddAsync(string directory, CancellationToken cancellationToken)
        {
            var entry = Reference(directory);
            try
            {
                await entry.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                Dereference(directory, entry);
                throw;
            }

            _held.Push((directory, entry));
        }

        public void Dispose()
        {
            while (_held.TryPop(out var held))
            {
                held.Entry.Gate.Release();
                Dereference(held.Directory, held.Entry);
            }
        }
    }
}
