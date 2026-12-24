using System.Buffers;
using DotBoxD.Capabilities;
using DotBoxD.Codecs.MessagePack;
using DotBoxD.Services.Diagnostics;
using DotBoxD.Services.Exceptions;
using DotBoxD.Services.Peer;
using DotBoxD.Services.Serialization;
using DotBoxD.Services.Server;
using DotBoxD.Services.Tests.Support;
using Xunit;

namespace DotBoxD.Services.Tests.Capabilities;

public sealed class RpcGrantExpiryTests
{
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task Unary_call_running_at_grant_expiry_is_answered_with_capability_denied()
    {
        var identity = new PluginIdentity("expiring", "1");
        var policy = new CapabilityPolicy(identity, 1, [new("work.run")],
            [new("work.run", "Work", ["Run"], DateTimeOffset.UtcNow.AddMilliseconds(750))]);
        var dispatcher = new BlockingDispatcher();
        var serializer = new MessagePackRpcSerializer();
        var (left, right) = InMemoryPipe.CreateConnectionPair();
        await using var server = RpcPeer.Over(left, serializer, new RpcPeerOptions
        {
            InboundCapabilitySession = new CapabilitySession(identity, 1),
            InboundCapabilityPolicy = policy,
            InboundCapabilityResolver = static (_, _, _) => "work.run"
        }).Provide(dispatcher).Start();
        await using var client = RpcPeer.Over(right, serializer, new RpcPeerOptions
        {
            RequestTimeout = Timeout.InfiniteTimeSpan
        }).Start();

        var call = client.InvokeAsync("Work", "Run");
        await dispatcher.Started.Task.WaitAsync(TestTimeout);

        var error = await Assert.ThrowsAsync<RemoteServiceException>(() => call.WaitAsync(TestTimeout));
        Assert.Equal(RpcErrorTypes.CapabilityDenied, error.RemoteExceptionType);
    }

    [Fact]
    public async Task Expiry_cancels_the_request_and_records_the_cause()
    {
        using var request = new CancellationTokenSource();
        using var expiry = new RpcGrantExpiry(request, CancellationToken.None);

        Assert.True(expiry.TrySchedule(DateTimeOffset.UtcNow.AddMilliseconds(50)));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => Task.Delay(TestTimeout, request.Token));

        Assert.True(expiry.CancelledRequest);
    }

    [Fact]
    public async Task Request_cancelled_before_expiry_is_not_attributed_to_the_grant()
    {
        using var request = new CancellationTokenSource();
        using var expiry = new RpcGrantExpiry(request, CancellationToken.None);
        Assert.True(expiry.TrySchedule(DateTimeOffset.UtcNow.AddMilliseconds(50)));

        request.Cancel();
        await Task.Delay(TimeSpan.FromMilliseconds(250));

        Assert.False(expiry.CancelledRequest);
    }

    private sealed class BlockingDispatcher : IServiceDispatcher
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public string ServiceName => "Work";

        public Task DispatchAsync(
            string method,
            ReadOnlyMemory<byte> payload,
            ISerializer serializer,
            IInstanceRegistry registry,
            IBufferWriter<byte> output,
            CancellationToken ct = default)
        {
            Started.TrySetResult();
            return Task.Delay(Timeout.InfiniteTimeSpan, ct);
        }
    }
}
