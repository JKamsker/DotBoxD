using System.Buffers;
using DotBoxD.Codecs.MessagePack;
using DotBoxD.Services.Buffers;
using DotBoxD.Services.Peer;
using DotBoxD.Services.Protocol;
using DotBoxD.Services.Serialization;
using DotBoxD.Services.Server;
using DotBoxD.Services.Streaming.Frames;
using DotBoxD.Services.Streaming.Remote;
using DotBoxD.Services.Tests.Support;
using DotBoxD.Services.Transport;
using Xunit;

namespace DotBoxD.Services.Tests.Streaming.Lifecycle;

public sealed class UploadAfterEarlyResponseTests
{
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(10);

    /// <summary>The request's write reports its end only after the response arrived and the call's deadline passed.</summary>
    [Fact]
    public async Task Upload_starts_when_the_request_write_ends_after_the_response_and_the_deadline()
    {
        var (clientPipe, serverPipe) = InMemoryPipe.CreateConnectionPair();
        await using var server = RpcPeer.Over(serverPipe, new MessagePackRpcSerializer()).Provide(new EchoDispatcher()).Start();
        await using var client = RpcPeer.Over(new LateRequestWriteChannel(clientPipe), new MessagePackRpcSerializer(), new RpcPeerOptions
        {
            RequestTimeout = TimeSpan.FromMilliseconds(400)
        }).Start();
        var content = Enumerable.Range(0, 50_000).Select(i => (byte)i).ToArray();
        var handle = client.ReserveStream(RpcStreamKind.Binary);

        await using var echo = await client.InvokeStreamAsync(
            "Echo", "Run", handle, [RpcStreamAttachment.FromStream(handle, new MemoryStream(content))]).WaitAsync(TestTimeout);
        var received = new MemoryStream();
        await echo.CopyToAsync(received).WaitAsync(TestTimeout);

        Assert.Equal(content, received.ToArray());
    }

    private sealed class LateRequestWriteChannel(IRpcChannel inner) : IRpcChannel
    {
        public bool IsConnected => inner.IsConnected;

        public string RemoteEndpoint => inner.RemoteEndpoint;

        public async Task SendAsync(ReadOnlyMemory<byte> data, CancellationToken ct = default)
        {
            Assert.True(MessageFramer.TryReadFrameHeader(data, out _, out var type));
            await inner.SendAsync(data, ct);
            if (type == MessageType.Request)
            {
                await Task.Delay(TimeSpan.FromSeconds(1), ct);
            }
        }

        public Task<Payload> ReceiveAsync(CancellationToken ct = default) => inner.ReceiveAsync(ct);

        public ValueTask DisposeAsync() => inner.DisposeAsync();
    }

    private sealed class EchoDispatcher : IServiceDispatcher
    {
        public string ServiceName => "Echo";

        public Task DispatchAsync(
            string method,
            ReadOnlyMemory<byte> payload,
            ISerializer serializer,
            IInstanceRegistry registry,
            IBufferWriter<byte> output,
            CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task DispatchAsync(
            string method,
            ReadOnlyMemory<byte> payload,
            ISerializer serializer,
            IInstanceRegistry registry,
            IBufferWriter<byte> output,
            IRpcStreamingContext streaming,
            CancellationToken ct = default)
        {
            streaming.SetResponse(streaming.GetStream(serializer.Deserialize<RpcStreamHandle>(payload)));
            return Task.CompletedTask;
        }
    }
}
