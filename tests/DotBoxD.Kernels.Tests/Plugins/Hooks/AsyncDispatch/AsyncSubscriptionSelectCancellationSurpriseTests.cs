using DotBoxD.Plugins;
using DotBoxD.Plugins.Runtime;

namespace DotBoxD.Kernels.Tests.Plugins.Hooks;

public sealed class AsyncSubscriptionSelectCancellationSurpriseTests
{
    [Fact]
    public async Task Cancellation_during_async_select_stops_queued_delivery_before_the_local_handler()
    {
        var projectionEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseProjection = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var faultReported = new TaskCompletionSource<SubscriptionDeliveryFault>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var handlerCalls = 0;
        using var cancellation = new CancellationTokenSource();
        using var server = PluginServer.Create(onSubscriptionFault: fault => faultReported.TrySetResult(fault));

        var pipeline = server.Subscriptions.On<Ping>()
            .Select(async (_, _) =>
            {
                projectionEntered.TrySetResult();
                return await releaseProjection.Task.ConfigureAwait(false);
            })
            .RunLocal(_ => handlerCalls++);

        server.Subscriptions.Publish(new Ping(), cancellation.Token);

        await projectionEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        cancellation.Cancel();
        releaseProjection.TrySetResult(42);
        await pipeline.LastQueuedDelivery!.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(0, handlerCalls);
        Assert.False(faultReported.Task.IsCompleted);
    }

    private sealed record Ping;
}
