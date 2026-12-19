using DotBoxD.Plugins;

namespace DotBoxD.Kernels.Tests.Plugins.Hooks.Performance;

[Collection(AllocationMeasurementCollection.Name)]
[Trait(AllocationMeasurementCollection.TraitName, AllocationMeasurementCollection.TraitValue)]
public sealed class SubscriptionPipelineAllocationTests
{
    private const int WarmupIterations = 100;
    private const int MeasuredIterations = 10_000;

    [Fact]
    public void Empty_pipeline_publish_does_not_allocate_delivery_state()
    {
        using var server = PluginServer.Create();
        server.Subscriptions.On<Ping>();
        var value = new Ping(42);

        PublishMany(server, value, WarmupIterations);

        // Measured per call, publishing allocates nothing. What the window can still catch is the runtime tiering up
        // the code it runs, which allocates on this thread: the callees are promoted in the background shortly after
        // warm-up (slower while earlier tests keep the JIT busy), so the window waits for that to finish.
        Thread.Sleep(TimeSpan.FromSeconds(1));
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        PublishMany(server, value, MeasuredIterations);

        var allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
        Assert.Equal(0, allocated);
    }

    // Optimized up front, so the measured loop is not itself swapped to optimized code mid-run (on-stack replacement).
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
    private static void PublishMany(PluginServer server, Ping value, int iterations)
    {
        for (var i = 0; i < iterations; i++)
        {
            server.Subscriptions.Publish(value);
        }
    }

    private readonly record struct Ping(int Value);
}
