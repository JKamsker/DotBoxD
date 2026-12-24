using DotBoxD.Plugins;

namespace DotBoxD.Kernels.Tests.Plugins.Hooks;

/// <summary>An async <c>Select</c> on the in-process pipelines hands on the awaited value, not the task.</summary>
public sealed class AsyncSelectTests
{
    private sealed record Ping(int Value);

    [Fact]
    public async Task A_hook_chain_awaits_each_async_select()
    {
        using var server = PluginServer.Create();
        var received = new List<string>();
        server.Hooks.On<Ping>()
            .Select(async (ping, ctx) =>
            {
                await Task.Yield();
                return ping.Value * 2;
            })
            .Where(doubled => doubled > 10)
            .Select(async (doubled, ctx) =>
            {
                await Task.Yield();
                return "v:" + doubled;
            })
            .RunLocal(received.Add);

        await server.Hooks.PublishAsync(new Ping(5));
        await server.Hooks.PublishAsync(new Ping(21));

        Assert.Equal(["v:42"], received);
    }

    [Fact]
    public async Task A_subscription_chain_awaits_each_async_select()
    {
        using var server = PluginServer.Create();
        var received = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        server.Subscriptions.On<Ping>()
            .Select(async (ping, ctx) =>
            {
                await Task.Yield();
                return ping.Value * 2;
            })
            .Select(async (doubled, ctx) =>
            {
                await Task.Yield();
                return "v:" + doubled;
            })
            .RunLocal(value => { received.TrySetResult(value); });

        server.Subscriptions.Publish(new Ping(21));

        Assert.Equal("v:42", await received.Task.WaitAsync(TimeSpan.FromSeconds(30)));
    }
}
