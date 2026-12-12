using DotBoxD.Services.Buffers;
using DotBoxD.Services.Testing;
using DotBoxD.Services.Transport;
using Xunit;

namespace DotBoxD.Services.Tests.Transport;

public sealed class FaultPlanBoundaryTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Pre_canceled_calls_do_not_advance_the_fault_plan(bool send)
    {
        var inner = new RecordingChannel();
        var operations = new List<int>();
        await using var channel = new FaultInjectingRpcChannel(inner, (_, count, _) =>
        {
            operations.Add(count);
            return ValueTask.CompletedTask;
        });

        var canceled = new CancellationToken(canceled: true);
        if (send)
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => channel.SendAsync(new byte[] { 1 }, canceled));
            await channel.SendAsync(new byte[] { 1 });
        }
        else
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => channel.ReceiveAsync(canceled));
            using var payload = await channel.ReceiveAsync();
        }

        Assert.Equal([1], operations);
        Assert.Equal(1, inner.Calls);
    }

    [Fact]
    public async Task Receive_hook_can_cancel_before_an_inner_channel_that_ignores_tokens()
    {
        var inner = new RecordingChannel();
        using var source = new CancellationTokenSource();
        await using var channel = new FaultInjectingRpcChannel(inner, async (_, _, _) =>
        {
            await Task.Yield();
            source.Cancel();
        });

        var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => channel.ReceiveAsync(source.Token));

        Assert.Equal(source.Token, error.CancellationToken);
        Assert.Equal(0, inner.Calls);
    }

    [Fact]
    public async Task A_transform_can_cancel_before_the_transformed_payload_is_sent()
    {
        var inner = new RecordingChannel();
        using var source = new CancellationTokenSource();
        await using var channel = new FaultInjectingRpcChannel(inner, static (_, _, _) => default, async (data, _, _) =>
        {
            await Task.Yield();
            source.Cancel();
            return data;
        });

        var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => channel.SendAsync(new byte[] { 1 }, source.Token));

        Assert.Equal(source.Token, error.CancellationToken);
        Assert.Equal(0, inner.Calls);
    }

    private sealed class RecordingChannel : IRpcChannel
    {
        public int Calls { get; private set; }
        public bool IsConnected => true;
        public string RemoteEndpoint => "test";

        public Task SendAsync(ReadOnlyMemory<byte> data, CancellationToken ct = default)
        {
            Calls++;
            return Task.CompletedTask;
        }

        public Task<Payload> ReceiveAsync(CancellationToken ct = default)
        {
            Calls++;
            return Task.FromResult(Payload.Empty);
        }

        public ValueTask DisposeAsync() => default;
    }
}
