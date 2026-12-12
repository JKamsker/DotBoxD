using DotBoxD.Queryable.Authoring;
using Xunit.Abstractions;

namespace DotBoxD.Kernels.Tests.Queryable;

[Collection(AllocationMeasurementCollection.Name)]
public sealed class QueryRouteRegistrationTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData(false, 1024)]
    [InlineData(true, 3072)]
    [Trait("Category", "AllocationMeasurement")]
    public async Task Indexing_equalities_has_bounded_overhead_over_range_filters(bool composite, int budget)
    {
        var query = new EventQueryHost().Query<Row>();
        var indexed = composite
            ? query.Where(r => r.E == 5 && r.C == 3 && r.B == 2 && r.A == 1 && r.D == 4)
            : query.Where(r => r.A == 1);
        var broad = composite
            ? query.Where(r => r.E > 5 && r.C > 3 && r.B > 2 && r.A > 1 && r.D > 4)
            : query.Where(r => r.A > 1);

        var indexedBytes = await MeasureRegistrationAsync(indexed);
        var broadBytes = await MeasureRegistrationAsync(broad);
        output.WriteLine($"Bytes per subscription, indexed {indexedBytes}, broad {broadBytes}.");
        Assert.True(indexedBytes <= broadBytes + budget,
            $"Indexing added {indexedBytes - broadBytes} bytes per subscription, budget {budget}.");
    }

    [Fact]
    public async Task Reordered_and_repeated_paths_share_a_group_without_reordering_the_plan()
    {
        var host = new EventQueryHost();
        var query = host.Query<Row>();
        var calls = new List<int>();
        using var first = await query.Where(r => r.E == 5 && r.A == 1 && r.E == 5)
            .SubscribeAsync((_, _) => { calls.Add(1); return ValueTask.CompletedTask; });
        using var other = await query.Where(r => r.B == 2)
            .SubscribeAsync((_, _) => { calls.Add(2); return ValueTask.CompletedTask; });
        using var last = await query.Where(r => r.A == 1 && r.E == 5)
            .SubscribeAsync((_, _) => { calls.Add(3); return ValueTask.CompletedTask; });

        var context = new HookContext(new InMemoryPluginMessageSink(), CancellationToken.None);
        await host.PublishAsync(new Row(1, 2, 3, 4, 5), context);

        Assert.Equal(new[] { 1, 3, 2 }, calls);
        Assert.Equal(new[] { "E", "A", "E" }, first.Plan.RoutingKeys.Select(key => key.Path));
    }

    private static async Task<long> MeasureRegistrationAsync(EventQuery<Row> query)
    {
        // Keep one subscription active so each registration sees the same warmed index and bucket size.
        using var anchor = await query.SubscribeAsync(static (_, _) => ValueTask.CompletedTask);
        const int iterations = 128;
        long bytes = 0;
        for (var i = 0; i < iterations; i++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            using var subscription = await query.SubscribeAsync(static (_, _) => ValueTask.CompletedTask);
            bytes += GC.GetAllocatedBytesForCurrentThread() - before;
        }

        return bytes / iterations;
    }

    private sealed record Row(int A, int B, int C, int D, int E);
}
