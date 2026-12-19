using DotBoxD.Plugins.Runtime;
using DotBoxD.Plugins.Runtime.Hooks;

namespace DotBoxD.Kernels.Tests.PluginAnalyzer.Runtime;

// A plugin that stops answering its RunLocal pushes must not grow the host's pending work without bound: the
// subscription keeps a fixed number of deliveries in flight and drops (and reports) the rest for that plugin only.
public sealed partial class RemoteRunLocalChainRuntimeTests
{
    [Fact]
    public async Task Unanswered_subscription_pushes_are_capped_and_overflow_is_reported()
    {
        var package = LowerToPackage(RemoteRunLocalSource);
        var faults = new System.Collections.Concurrent.ConcurrentQueue<SubscriptionDeliveryFault>();
        using var server = DotBoxD.Plugins.PluginServer.Create(
            new InMemoryPluginMessageSink(),
            defaultPolicy: ChainPolicy(),
            onSubscriptionFault: faults.Enqueue);
        var kernel = await server.InstallAsync(package);
        var stuck = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var pushes = 0;
        RemoteLocalPush push = (_, _, _) =>
        {
            Interlocked.Increment(ref pushes);
            return new ValueTask(stuck.Task);
        };
        server.Subscriptions.On<ChainAggroEvent>().UseProjecting(kernel, "sub-stuck", push);
        const int published = 100;
        var limit = SubscriptionDeliveryLane.DefaultMaxInFlight;

        for (var i = 0; i < published; i++)
        {
            server.Subscriptions.Publish(new ChainAggroEvent("monster-" + i, 1));
        }

        await WaitUntilAsync(() => Volatile.Read(ref pushes) == limit && faults.Count == published - limit);
        Assert.All(faults, f => Assert.IsType<SubscriptionOverflowException>(f.Exception));
        Assert.True(kernel.Usage.Executions >= limit);

        stuck.SetResult();
        await WaitUntilAsync(() => Volatile.Read(ref pushes) > limit, publish: () =>
            server.Subscriptions.Publish(new ChainAggroEvent("monster-late", 1)));
    }

    [Fact]
    public async Task Delivery_lane_releases_its_slot_when_a_delivery_completes_or_throws()
    {
        var gate = new TaskCompletionSource();
        var throwNext = false;
        var bounded = SubscriptionDeliveryLane.Bound<int, object?>((value, _, _) =>
            throwNext ? throw new InvalidOperationException("boom") : new ValueTask(gate.Task));
        var context = new HookContext(new InMemoryPluginMessageSink(), CancellationToken.None);

        var held = Enumerable.Range(0, SubscriptionDeliveryLane.DefaultMaxInFlight)
            .Select(i => bounded(i, context, null))
            .ToArray();
        var overflow = bounded(-1, context, null);

        Assert.True(overflow.IsFaulted);
        Assert.IsType<SubscriptionOverflowException>(overflow.AsTask().Exception!.InnerException);
        gate.SetResult();
        // Continuations usually run inline, but the runtime may queue them; wait rather than assume.
        await WaitUntilAsync(() => held.All(delivery => delivery.IsCompleted));
        throwNext = true;
        Assert.True(bounded(1, context, null).IsFaulted);
        throwNext = false;
        Assert.True(bounded(2, context, null).IsCompletedSuccessfully);
    }

    private static async Task WaitUntilAsync(Func<bool> condition, Action? publish = null)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "Condition was not met within 10 seconds.");
            publish?.Invoke();
            await Task.Delay(20);
        }
    }
}
