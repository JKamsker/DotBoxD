using DotBoxD.Queryable.Authoring;

namespace DotBoxD.Kernels.Tests.Queryable;

/// <summary>Holds a publish open across subscription changes, which must not reach its snapshot.</summary>
public sealed class EventQueryPausedPublishTests
{
    private static readonly HookContext Context = new(new InMemoryPluginMessageSink(), CancellationToken.None);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_paused_publish_keeps_its_candidates_while_later_leaves_change(bool broad)
    {
        const int Count = 1_100;
        var host = new EventQueryHost();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = new List<int>();
        var handles = new List<EventQuerySubscriptionHandle>();
        for (var i = 0; i < Count; i++)
        {
            await Add(i);
        }

        var publish = host.PublishAsync(new Event(7, 7), Context).AsTask();
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        // Add first: disposing copies the nodes that an append could wrongly modify in place.
        for (var i = Count; i < Count + 100; i++)
        {
            await Add(i);
        }

        for (var i = 0; i < Count; i += 2)
        {
            handles[i].Dispose();
        }

        resume.TrySetResult();
        await publish.WaitAsync(TimeSpan.FromSeconds(30));
        // Entry 0 was already running. Other disposed entries are skipped, and new ones wait for the next event.
        Assert.Equal(Enumerable.Range(0, Count).Where(i => i == 0 || i % 2 == 1), calls);

        calls.Clear();
        await host.PublishAsync(new Event(7, 7), Context);
        Assert.Equal(Enumerable.Range(0, Count + 100).Where(i => i >= Count || i % 2 == 1), calls);

        async Task Add(int id)
        {
            var query = broad ? host.Query<Event>() : host.Query<Event>().Where(e => e.A == 7);
            handles.Add(await query.SubscribeAsync(async (_, _) =>
            {
                calls.Add(id);
                if (id == 0 && entered.TrySetResult())
                {
                    await resume.Task;
                }
            }));
        }
    }

    [Fact]
    public async Task A_paused_publish_does_not_see_changes_to_the_key_index()
    {
        var host = new EventQueryHost();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = new List<string>();

        // The broad handler pauses the publish before it looks up the key.
        _ = await host.Query<Event>().SubscribeAsync(async (_, _) =>
        {
            entered.TrySetResult();
            await resume.Task;
        });
        for (var i = 0; i < 100; i++)
        {
            var value = i;
            _ = await host.Query<Event>().Where(e => e.A == value).SubscribeAsync(Handler("old"));
        }

        var publishes = new[] { 7, 1_007 }.Select(a => host.PublishAsync(new Event(a, 0), Context).AsTask()).ToArray();
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        foreach (var value in new[] { 7, 1_007 })
        {
            _ = await host.Query<Event>().Where(e => e.A == value).SubscribeAsync(Handler("new"));
        }

        resume.TrySetResult();
        await Task.WhenAll(publishes).WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Equal(["old"], calls);

        Func<Event, HookContext, ValueTask> Handler(string name) => (_, _) =>
        {
            lock (calls)
            {
                calls.Add(name);
            }

            return ValueTask.CompletedTask;
        };
    }

    private sealed record Event(int A, int B);
}
