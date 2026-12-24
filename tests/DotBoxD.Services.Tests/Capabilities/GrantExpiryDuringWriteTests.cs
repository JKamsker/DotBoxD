using System.Buffers;
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using DotBoxD.Capabilities;
using DotBoxD.Codecs.MessagePack;
using DotBoxD.Services.Buffers;
using DotBoxD.Services.Diagnostics;
using DotBoxD.Services.Exceptions;
using DotBoxD.Services.Peer;
using DotBoxD.Services.Protocol;
using DotBoxD.Services.Serialization;
using DotBoxD.Services.Server;
using DotBoxD.Services.Streaming.Remote;
using DotBoxD.Services.Tests.Support;
using DotBoxD.Services.Transport;
using Xunit;

namespace DotBoxD.Services.Tests.Capabilities;

public sealed class GrantExpiryDuringWriteTests
{
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task Response_write_started_before_expiry_is_finished()
    {
        await using var fixture = new Fixture(MessageType.Response);

        await fixture.Client.InvokeAsync("Work", "Run").WaitAsync(TestTimeout);

        Assert.Equal([MessageType.Response], fixture.Channel.Sent);
    }

    [Fact]
    public async Task Stream_item_write_started_before_expiry_is_finished_then_the_stream_ends_with_one_error()
    {
        await using var fixture = new Fixture(MessageType.StreamItem);
        var items = new List<int>();

        var error = await Assert.ThrowsAsync<RemoteServiceException>(async () =>
        {
            using var limit = new CancellationTokenSource(TestTimeout);
            await foreach (var item in fixture.Client.InvokeAsyncEnumerable<int>("Work", "Stream").WithCancellation(limit.Token))
            {
                items.Add(item);
            }
        });

        Assert.Equal(RpcErrorTypes.CapabilityDenied, error.RemoteExceptionType);
        Assert.Equal([0], items);
        Assert.Equal([MessageType.Response, MessageType.StreamItem, MessageType.StreamError], fixture.Channel.Sent);
    }

    private sealed class Fixture : IAsyncDisposable
    {
        private readonly RpcPeer _server;

        public Fixture(MessageType heldFrame)
        {
            var identity = new PluginIdentity("expiring", "1");
            var expiresAt = DateTimeOffset.UtcNow.AddMilliseconds(750);
            var serializer = new MessagePackRpcSerializer();
            var (left, right) = InMemoryPipe.CreateConnectionPair();
            Channel = new SlowWriteChannel(left, heldFrame, expiresAt.AddMilliseconds(500));
            _server = RpcPeer.Over(Channel, serializer, new RpcPeerOptions
            {
                InboundCapabilitySession = new CapabilitySession(identity, 1),
                InboundCapabilityPolicy = new CapabilityPolicy(identity, 1, [new("work.run")],
                    [new("work.run", "Work", ["Run", "Stream"], expiresAt)]),
                InboundCapabilityResolver = static (_, _, _) => "work.run"
            }).Provide(new WorkDispatcher()).Start();
            Client = RpcPeer.Over(right, serializer, new RpcPeerOptions { RequestTimeout = Timeout.InfiniteTimeSpan }).Start();
        }

        public RpcPeer Client { get; }

        public SlowWriteChannel Channel { get; }

        public async ValueTask DisposeAsync()
        {
            await Client.DisposeAsync();
            await _server.DisposeAsync();
        }
    }

    /// <summary>Holds one kind of frame mid-write past the grant expiry; like a stream, a cancelled write fails.</summary>
    private sealed class SlowWriteChannel(IRpcChannel inner, MessageType heldFrame, DateTimeOffset heldUntil) : IRpcChannel
    {
        public ConcurrentQueue<MessageType> Sent { get; } = new();

        public bool IsConnected => inner.IsConnected;

        public string RemoteEndpoint => inner.RemoteEndpoint;

        public async Task SendAsync(ReadOnlyMemory<byte> data, CancellationToken ct = default)
        {
            Assert.True(MessageFramer.TryReadFrameHeader(data, out _, out var type));
            var remaining = heldUntil - DateTimeOffset.UtcNow;
            if (type == heldFrame && remaining > TimeSpan.Zero)
            {
                await Task.Delay(remaining, ct);
            }

            await inner.SendAsync(data, ct);
            Sent.Enqueue(type);
        }

        public Task<Payload> ReceiveAsync(CancellationToken ct = default) => inner.ReceiveAsync(ct);

        public ValueTask DisposeAsync() => inner.DisposeAsync();
    }

    private sealed class WorkDispatcher : IServiceDispatcher
    {
        public string ServiceName => "Work";

        public Task DispatchAsync(
            string method,
            ReadOnlyMemory<byte> payload,
            ISerializer serializer,
            IInstanceRegistry registry,
            IBufferWriter<byte> output,
            CancellationToken ct = default) => Task.CompletedTask;

        public Task DispatchAsync(
            string method,
            ReadOnlyMemory<byte> payload,
            ISerializer serializer,
            IInstanceRegistry registry,
            IBufferWriter<byte> output,
            IRpcStreamingContext streaming,
            CancellationToken ct = default)
        {
            if (method == "Stream")
            {
                streaming.SetResponse(CountAsync());
            }

            return Task.CompletedTask;
        }

        private static async IAsyncEnumerable<int> CountAsync([EnumeratorCancellation] CancellationToken ct = default)
        {
            for (var i = 0; ; i++)
            {
                yield return i;
                await Task.Delay(1, ct);
            }
        }
    }
}
