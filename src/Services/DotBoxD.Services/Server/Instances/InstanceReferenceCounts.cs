using System.Runtime.CompilerServices;

namespace DotBoxD.Services.Server;

/// <summary>
/// Reference-identity multiset so registry bookkeeping (registrations per instance, active leases per
/// instance) is O(1) per operation instead of scanning every registered value. Not thread-safe; the
/// owning registry guards it with its own lock.
/// </summary>
internal sealed class InstanceReferenceCounts
{
    private readonly Dictionary<object, int> _counts = new(ReferenceComparer.Instance);

    public bool Contains(object instance) => _counts.ContainsKey(instance);

    public void Add(object instance)
        => _counts[instance] = _counts.TryGetValue(instance, out var count) ? count + 1 : 1;

    /// <summary>Removes one reference; returns <see langword="true"/> when none remain.</summary>
    public bool Remove(object instance)
    {
        if (!_counts.TryGetValue(instance, out var count))
        {
            return true;
        }

        if (count > 1)
        {
            _counts[instance] = count - 1;
            return false;
        }

        _counts.Remove(instance);
        return true;
    }

    /// <summary>Drops every reference to <paramref name="instance"/>; returns whether any existed.</summary>
    public bool RemoveAll(object instance) => _counts.Remove(instance);

    private sealed class ReferenceComparer : IEqualityComparer<object>
    {
        public static readonly ReferenceComparer Instance = new();

        public new bool Equals(object? x, object? y) => ReferenceEquals(x, y);

        public int GetHashCode(object obj) => RuntimeHelpers.GetHashCode(obj);
    }
}
