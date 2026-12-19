using DotBoxD.Services.Server;
using Xunit;

namespace DotBoxD.Services.Tests.Server;

/// <summary>
/// Regression: releasing one sub-service instance snapshotted every registered value to check whether the
/// instance was still registered under another id, so a peer holding many instances made each release
/// O(n) in time and allocation. Release bookkeeping is now O(1).
/// </summary>
public sealed class InstanceRegistryReleaseCostTests
{
    [Fact]
    public void Release_allocation_does_not_grow_with_the_number_of_registered_instances()
    {
        var small = MeasureRelease(registered: 2);
        var large = MeasureRelease(registered: 1_000);

        // The old values snapshot alone allocated ~8 KB for 1,000 instances.
        Assert.True(large - small < 1_024, $"Release allocated {small} bytes with 2 instances and {large} with 1,000.");
    }

    [Fact]
    public void An_instance_registered_twice_is_disposed_only_after_its_last_release()
    {
        var registry = new InstanceRegistry();
        var instance = new CountingDisposable();
        var first = registry.Register("svc", instance);
        var second = registry.Register("svc", instance);

        registry.Release("svc", first);
        Assert.Equal(0, instance.Disposals);
        Assert.True(registry.TryGet("svc", second, out _));

        registry.Release("svc", second);
        Assert.Equal(1, instance.Disposals);
    }

    private static long MeasureRelease(int registered)
    {
        var registry = new InstanceRegistry(maxInstances: registered + 1);
        var ids = new string[registered];
        for (var i = 0; i < registered; i++)
        {
            ids[i] = registry.Register("svc", new object());
        }

        // Warm the release path once so JIT/first-use allocations are excluded.
        registry.Release("svc", ids[0]);
        var before = GC.GetAllocatedBytesForCurrentThread();
        registry.Release("svc", ids[1]);
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    private sealed class CountingDisposable : IDisposable
    {
        public int Disposals { get; private set; }

        public void Dispose() => Disposals++;
    }
}
