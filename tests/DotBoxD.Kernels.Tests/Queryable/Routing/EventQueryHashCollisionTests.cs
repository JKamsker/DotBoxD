using System.Globalization;
using DotBoxD.Queryable.Authoring;

namespace DotBoxD.Kernels.Tests.Queryable;

/// <summary>Covers routing keys whose 32-bit hash codes are equal, which share one slot of the index.</summary>
public sealed class EventQueryHashCollisionTests
{
    private static readonly HookContext Context = new(new InMemoryPluginMessageSink(), CancellationToken.None);
    private static readonly (string First, string Second) Colliding = FindCollision();

    private readonly EventQueryHost _host = new();
    private readonly List<string> _calls = [];

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    public async Task Colliding_keys_stay_separate_through_any_order_of_changes(int fillers)
    {
        // Alone, the colliding pair is the whole index; with the fillers it sits below branches.
        for (var i = 0; i < fillers; i++)
        {
            await Add($"filler-{i}", "filler");
        }

        var (first, second) = Colliding;
        foreach (var (a, b) in new[] { (first, second), (second, first) })
        {
            var a1 = await Add(a, "a1");
            var b1 = await Add(b, "b1");
            var a2 = await Add(a, "a2");
            var b2 = await Add(b, "b2");
            await AssertCalls(a, "a1", "a2");
            await AssertCalls(b, "b1", "b2");

            a2.Dispose();
            await AssertCalls(a, "a1");
            await AssertCalls(b, "b1", "b2");

            b1.Dispose();
            await AssertCalls(a, "a1");
            await AssertCalls(b, "b2");

            a1.Dispose();
            await AssertCalls(a);
            await AssertCalls(b, "b2");

            b2.Dispose();
            await AssertCalls(b);
        }

        Assert.Equal(fillers != 0, _host.HasSubscriptions<Event>());
    }

    [Fact]
    public async Task Group_order_counts_the_earliest_registration_behind_a_collision()
    {
        var (first, second) = Colliding;
        var oldest = await Add(first, "oldest");
        _ = await Add(second, "second");
        _ = await _host.Query<Event>().Where(e => e.Other == 1).SubscribeAsync(Handler("other"));
        _ = await Add(first, "newest");

        // The first key now starts after the other shape, but its colliding neighbour keeps the group ahead.
        oldest.Dispose();

        await AssertCalls(first, "newest", "other");
        await AssertCalls(second, "second", "other");
    }

    private ValueTask<EventQuerySubscriptionHandle> Add(string key, string name)
        => _host.Query<Event>().Where(e => e.Key == key).SubscribeAsync(Handler(name));

    private Func<Event, HookContext, ValueTask> Handler(string name) => (_, _) =>
    {
        _calls.Add(name);
        return ValueTask.CompletedTask;
    };

    private async Task AssertCalls(string key, params string[] expected)
    {
        _calls.Clear();
        await _host.PublishAsync(new Event(key, 1), Context);
        Assert.Equal(expected, _calls);
    }

    // String hashes are randomized per process, so search for a pair instead of hard-coding one. This mirrors
    // the composite key that EventQueryRoutingKey builds for a string: a type marker, the text, a separator.
    private static (string First, string Second) FindCollision()
    {
        var keys = new Dictionary<int, string>();
        for (var i = 0; ; i++)
        {
            var key = i.ToString(CultureInfo.InvariantCulture);
            var hash = string.GetHashCode($"S{key}\u0001", StringComparison.Ordinal);
            if (!keys.TryAdd(hash, key))
            {
                return (keys[hash], key);
            }
        }
    }

    private sealed record Event(string Key, int Other);
}
