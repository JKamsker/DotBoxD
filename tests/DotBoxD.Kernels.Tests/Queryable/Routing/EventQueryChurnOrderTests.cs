using DotBoxD.Queryable.Authoring;

namespace DotBoxD.Kernels.Tests.Queryable;

/// <summary>Covers dispatch order while the routing index grows several levels deep and shrinks again.</summary>
public sealed class EventQueryChurnOrderTests
{
    private static readonly HookContext Context = new(new InMemoryPluginMessageSink(), CancellationToken.None);

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task Random_churn_dispatches_in_the_same_order_as_a_flat_model(int seed)
    {
        var random = new Random(seed);
        var host = new EventQueryHost();
        var calls = new List<int>();
        var live = new List<Registration>();
        var nextId = 0;

        // Grow until lists span several leaves, shrink to almost nothing, then grow and empty again.
        foreach (var target in new[] { 2_500, 40, 300, 0 })
        {
            while (live.Count != target)
            {
                var grow = random.Next(10) < (live.Count < target ? 8 : 2);
                if (grow || live.Count == 0)
                {
                    live.Add(await Register(nextId++));
                }
                else
                {
                    var index = random.Next(4) == 0 ? 0 : random.Next(live.Count);
                    live[index].Handle.Dispose();
                    live.RemoveAt(index);
                }

                if (random.Next(200) == 0)
                {
                    await AssertMatchesModel();
                }
            }

            await AssertMatchesModel();
        }

        Assert.False(host.HasSubscriptions<Event>());

        async Task<Registration> Register(int id)
        {
            // Skew towards the broad list and one bucket so that both outgrow a single leaf.
            var shape = random.Next(4);
            var value = random.Next(2) == 0 ? 7 : random.Next(200);
            var query = host.Query<Event>();
            query = shape switch
            {
                0 => query,
                1 => query.Where(e => e.A == value),
                2 => query.Where(e => e.B == value),
                _ => query.Where(e => e.A == value && e.B == 7),
            };
            var handle = await query.SubscribeAsync((_, _) =>
            {
                calls.Add(id);
                return ValueTask.CompletedTask;
            });
            return new Registration(id, shape, value, handle);
        }

        async Task AssertMatchesModel()
        {
            foreach (var e in new[] { new Event(7, 7), new Event(random.Next(200), 7), new Event(-1, -1) })
            {
                calls.Clear();
                await host.PublishAsync(e, Context);
                Assert.Equal(Expected(e), calls);
            }
        }

        // Broad first, then each shape by its earliest surviving registration, then registration order.
        List<int> Expected(Event e)
            => live.GroupBy(r => r.Shape)
                .OrderBy(group => group.Key == 0 ? -1 : group.Min(r => r.Id))
                .SelectMany(group => group.OrderBy(r => r.Id))
                .Where(r => r.Shape switch
                {
                    0 => true,
                    1 => e.A == r.Value,
                    2 => e.B == r.Value,
                    _ => e.A == r.Value && e.B == 7,
                })
                .Select(r => r.Id)
                .ToList();
    }

    [Fact]
    public async Task A_three_level_list_keeps_its_order_while_it_is_thinned_out()
    {
        const int Count = 2_200;
        var random = new Random(4);
        var host = new EventQueryHost();
        var calls = new List<int>();
        var live = new List<(int Id, EventQuerySubscriptionHandle Handle)>();
        for (var i = 0; i < Count; i++)
        {
            await Add(i);
        }

        await AssertOrder();
        for (var id = Count; live.Count > 0; id++)
        {
            // Mostly remove, so that sparse nodes merge at every level, but keep appending in between.
            for (var i = 0; i < 40 && live.Count > 0; i++)
            {
                var index = random.Next(live.Count);
                live[index].Handle.Dispose();
                live.RemoveAt(index);
            }

            if (id < Count + 50)
            {
                await Add(id);
            }

            await AssertOrder();
        }

        Assert.False(host.HasSubscriptions<Event>());

        async Task Add(int id)
            => live.Add((id, await host.Query<Event>().SubscribeAsync((_, _) =>
            {
                calls.Add(id);
                return ValueTask.CompletedTask;
            })));

        async Task AssertOrder()
        {
            calls.Clear();
            await host.PublishAsync(new Event(0, 0), Context);
            Assert.Equal(live.Select(entry => entry.Id), calls);
        }
    }

    [Fact]
    public async Task Concurrent_churn_never_hides_or_repeats_a_stable_subscription()
    {
        const int Stable = 100;
        var host = new EventQueryHost();
        var seen = new AsyncLocal<List<int>?>();
        for (var i = 0; i < Stable; i++)
        {
            // Interleave with neighbours that come and go, so stable entries share nodes with them.
            var id = i;
            _ = await host.Query<Event>().Where(e => e.A == 7).SubscribeAsync((_, _) =>
            {
                seen.Value!.Add(id);
                return ValueTask.CompletedTask;
            });
            (await Churned(7)).Dispose();
        }

        using var stop = new CancellationTokenSource();
        var publishers = Enumerable.Range(0, 2).Select(_ => Task.Run(async () =>
        {
            var published = 0;
            while (!stop.IsCancellationRequested || published == 0)
            {
                var calls = new List<int>();
                seen.Value = calls;
                await host.PublishAsync(new Event(7, 7), Context);
                Assert.Equal(Enumerable.Range(0, Stable), calls);
                published++;
            }
        })).ToArray();
        try
        {
            await Task.WhenAll(Enumerable.Range(0, 2).Select(worker => Task.Run(async () =>
            {
                var random = new Random(worker);
                var handles = new Queue<EventQuerySubscriptionHandle>();
                for (var i = 0; i < 3_000; i++)
                {
                    handles.Enqueue(await Churned(random.Next(2) == 0 ? 7 : random.Next(500)));
                    if (handles.Count > 150)
                    {
                        handles.Dequeue().Dispose();
                    }
                }

                while (handles.TryDequeue(out var handle))
                {
                    handle.Dispose();
                }
            })));
        }
        finally
        {
            await stop.CancelAsync();
            await Task.WhenAll(publishers).WaitAsync(TimeSpan.FromSeconds(30));
        }

        ValueTask<EventQuerySubscriptionHandle> Churned(int value)
            => host.Query<Event>().Where(e => e.A == value).SubscribeAsync(static (_, _) => ValueTask.CompletedTask);
    }

    private sealed record Registration(int Id, int Shape, int Value, EventQuerySubscriptionHandle Handle);

    private sealed record Event(int A, int B);
}
