using DotBoxD.Plugins;

namespace DotBoxD.Kernels.Tests.Plugins.Hooks;

public sealed class AsyncSelectCancellationSurpriseTests
{
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(5);

    private sealed record Ping(int Value);

    [Fact]
    public async Task Cancellation_during_async_select_does_not_invoke_run_local_handler()
    {
        using var server = PluginServer.Create();
        using var cancellation = new CancellationTokenSource();
        var projectionStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseProjection = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var handlerCalls = 0;

        server.Hooks.On<Ping>()
            .Select(async (ping, _) =>
            {
                projectionStarted.SetResult();
                await releaseProjection.Task.WaitAsync(TestTimeout);
                return ping.Value * 2;
            })
            .RunLocal(_ => handlerCalls++);

        var publish = server.Hooks.PublishAsync(new Ping(21), cancellation.Token).AsTask();
        await projectionStarted.Task.WaitAsync(TestTimeout);

        cancellation.Cancel();
        releaseProjection.SetResult();

        var exception = await Assert.ThrowsAsync<OperationCanceledException>(() => publish);

        Assert.Equal(cancellation.Token, exception.CancellationToken);
        Assert.Equal(0, handlerCalls);
    }
}
