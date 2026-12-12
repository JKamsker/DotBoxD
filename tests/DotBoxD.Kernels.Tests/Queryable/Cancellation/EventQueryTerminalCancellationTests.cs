using DotBoxD.Queryable.Authoring;

namespace DotBoxD.Kernels.Tests.Queryable;

public sealed class EventQueryTerminalCancellationTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Caller_cancellation_is_observed_even_when_the_last_handler_returns_successfully(bool indexed)
    {
        using var source = new CancellationTokenSource();
        var host = new EventQueryHost();
        var query = host.Query<Sample>();
        using var handle = await (indexed ? query.Where(e => e.Id == 1) : query).SubscribeAsync(async (_, _) =>
        {
            await Task.Yield();
            source.Cancel();
        });

        var context = new HookContext(new InMemoryPluginMessageSink(), source.Token);
        var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(
            async () => await host.PublishAsync(new Sample(1), context));

        Assert.Equal(source.Token, error.CancellationToken);
        Assert.Equal(1, handle.Dispatches);
    }

    [Fact]
    public async Task Concurrent_handler_cancellation_keeps_the_callers_token_and_preserves_the_original_fault()
    {
        using var source = new CancellationTokenSource();
        var host = new EventQueryHost();
        var fault = new OperationCanceledException(new CancellationToken(canceled: true));
        using var handle = await host.Query<Sample>().SubscribeAsync((_, _) =>
        {
            source.Cancel();
            return ValueTask.FromException(fault);
        });

        var context = new HookContext(new InMemoryPluginMessageSink(), source.Token);
        var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(
            async () => await host.PublishAsync(new Sample(1), context));

        Assert.Equal(source.Token, error.CancellationToken);
        Assert.Same(fault, error.InnerException);
        Assert.Equal(0, handle.Dispatches);
    }

    [Fact]
    public async Task Handler_only_cancellation_stays_local_to_one_subscription()
    {
        var host = new EventQueryHost();
        using var canceled = await host.Query<Sample>().SubscribeAsync((_, _) =>
            ValueTask.FromCanceled(new CancellationToken(canceled: true)));
        using var next = await host.Query<Sample>().SubscribeAsync((_, _) => ValueTask.CompletedTask);

        await host.PublishAsync(new Sample(1), new HookContext(new InMemoryPluginMessageSink(), CancellationToken.None));

        Assert.Equal(0, canceled.Dispatches);
        Assert.Equal(1, next.Dispatches);
    }

    private sealed record Sample(int Id);
}
