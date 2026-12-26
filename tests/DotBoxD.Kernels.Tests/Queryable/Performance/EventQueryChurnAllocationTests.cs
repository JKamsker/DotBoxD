using DotBoxD.Queryable.Authoring;

namespace DotBoxD.Kernels.Tests.Queryable;

[Collection(AllocationMeasurementCollection.Name)]
[Trait(AllocationMeasurementCollection.TraitName, AllocationMeasurementCollection.TraitValue)]
public sealed class EventQueryChurnAllocationTests
{
    [Theory]
    [InlineData("bucket")]
    [InlineData("shared")]
    [InlineData("broad")]
    public void Removal_allocation_per_subscription_does_not_grow_with_the_subscription_count(string layout)
    {
        _ = RemovalBytesPerSubscription(layout, 50);

        var small = RemovalBytesPerSubscription(layout, 500);
        var large = RemovalBytesPerSubscription(layout, 5_000);

        // Copying whole buckets or indexes would cost about ten times more per removal here.
        Assert.True(large < small * 3, $"{layout}: {small} B per removal at 500 subscriptions, {large} B at 5,000.");
    }

    private static long RemovalBytesPerSubscription(string layout, int count)
    {
        var host = new EventQueryHost();
        var handles = new EventQuerySubscriptionHandle[count];
        for (var i = 0; i < count; i++)
        {
            var value = layout == "bucket" ? 7 : i;
            var query = host.Query<Event>();
            handles[i] = (layout == "broad" ? query : query.Where(e => e.A == value))
                .SubscribeAsync(static (_, _) => ValueTask.CompletedTask).GetAwaiter().GetResult();
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        foreach (var handle in handles)
        {
            handle.Dispose();
        }

        return (GC.GetAllocatedBytesForCurrentThread() - before) / count;
    }

    private sealed record Event(int A);
}
