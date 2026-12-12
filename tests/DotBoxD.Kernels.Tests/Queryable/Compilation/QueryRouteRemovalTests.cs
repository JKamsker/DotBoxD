using DotBoxD.Queryable.Authoring;
using Xunit.Abstractions;

namespace DotBoxD.Kernels.Tests.Queryable;

[Collection(AllocationMeasurementCollection.Name)]
public sealed class QueryRouteRemovalTests(ITestOutputHelper output)
{
    [Fact]
    [Trait("Category", "AllocationMeasurement")]
    public async Task Removing_a_subscription_does_not_rebuild_large_keys()
    {
        _ = await MeasureRemovalAsync("warmup");
        var small = await MeasureRemovalAsync("small");
        var large = await MeasureRemovalAsync(new string('x', 16_384));
        output.WriteLine($"Bytes allocated removing two subscriptions: small {small}, large {large}.");

        Assert.True(large <= small + 1024, $"Removal allocated {large} bytes versus {small} for a short key.");
    }

    [Fact]
    public async Task Removing_duplicates_preserves_the_surviving_subscription_and_sibling_bucket()
    {
        var host = new EventQueryHost();
        var context = new HookContext(new InMemoryPluginMessageSink(), CancellationToken.None);
        using var first = await host.Query<Row>().Where(r => r.Name == "A" && r.Id == 1)
            .SubscribeAsync(static (_, _) => ValueTask.CompletedTask);
        using var second = await host.Query<Row>().Where(r => r.Id == 1 && r.Name == "A")
            .SubscribeAsync(static (_, _) => ValueTask.CompletedTask);
        using var sibling = await host.Query<Row>().Where(r => r.Id == 1 && r.Name == "B")
            .SubscribeAsync(static (_, _) => ValueTask.CompletedTask);

        first.Dispose();
        first.Dispose();
        await host.PublishAsync(new Row("A", 1), context);
        second.Dispose();
        await host.PublishAsync(new Row("B", 1), context);

        Assert.Equal(0, first.Dispatches);
        Assert.Equal(1, second.Dispatches);
        Assert.Equal(1, sibling.Dispatches);
        sibling.Dispose();
        Assert.False(host.HasSubscriptions<Row>());
    }

    [Fact]
    public async Task Removing_the_middle_broad_subscription_preserves_both_neighbors_in_order()
    {
        var host = new EventQueryHost();
        var calls = new List<int>();
        var query = host.Query<Row>().Where(r => r.Id > 0);
        using var first = await query.SubscribeAsync((_, _) => { calls.Add(1); return ValueTask.CompletedTask; });
        using var second = await query.SubscribeAsync((_, _) => { calls.Add(2); return ValueTask.CompletedTask; });
        using var third = await query.SubscribeAsync((_, _) => { calls.Add(3); return ValueTask.CompletedTask; });

        second.Dispose();
        var context = new HookContext(new InMemoryPluginMessageSink(), CancellationToken.None);
        await host.PublishAsync(new Row("A", 1), context);
        Assert.Equal(new[] { 1, 3 }, calls);
    }

    private static async Task<long> MeasureRemovalAsync(string selected)
    {
        var host = new EventQueryHost();
        var query = host.Query<Row>().Where(r => r.Name == selected && r.Id == 1);
        using var first = await query.SubscribeAsync(static (_, _) => ValueTask.CompletedTask);
        using var second = await query.SubscribeAsync(static (_, _) => ValueTask.CompletedTask);

        var before = GC.GetAllocatedBytesForCurrentThread();
        first.Dispose();
        second.Dispose();
        var bytes = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.False(host.HasSubscriptions<Row>());
        return bytes;
    }

    private sealed record Row(string Name, int Id);
}
