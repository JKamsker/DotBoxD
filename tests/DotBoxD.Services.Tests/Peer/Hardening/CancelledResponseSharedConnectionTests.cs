using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using DotBoxD.Codecs.MessagePack;
using DotBoxD.Services.Peer;
using DotBoxD.Services.Protocol;
using DotBoxD.Services.Serialization;
using DotBoxD.Services.Server;
using DotBoxD.Services.Streaming.Remote;
using DotBoxD.Services.Tests.Transport.Send.TcpPooling;
using DotBoxD.Services.Transport;
using DotBoxD.Transports.Tcp;
using Xunit;

namespace DotBoxD.Services.Tests.Peer.Hardening;

/// <summary>A remote cancels its call, or closes its side, while the peer still writes the call's answer.</summary>
[Collection(TcpFrameSendOperationCollection.Name)]
public sealed class CancelledResponseSharedConnectionTests
{
    private const int HeldCalls = 4;
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(10);
    private static readonly MessagePackRpcSerializer Serializer = new();

    [Theory]
    [InlineData("Download", MessageType.Response, MessageType.Cancel)]
    [InlineData("Stream", MessageType.StreamItem, MessageType.StreamCancel)]
    public async Task Remote_cancel_during_a_write_leaves_the_connection_usable(
        string method,
        MessageType written,
        MessageType cancel)
    {
        await using var pair = await TcpSendTestPair.CreateAsync();
        await using var peer = RpcPeer.Over(pair.Connection, Serializer).Provide(new WorkDispatcher()).Start();
        await using var remote = new TcpConnection(pair.Peer);
        await StallWriteAsync(pair, remote, method);

        // The first response stream of a peer has id 1, and so on, like the calls here.
        for (var id = 1; id <= HeldCalls; id++)
        {
            using var frame = MessageFramer.FrameToPayload(id, cancel, ReadOnlySpan<byte>.Empty);
            await remote.SendAsync(frame.Memory);
        }

        await SendRequestAsync(remote, messageId: 99, "Small");
        await Task.Delay(100);

        var sawWritten = false;
        while (true)
        {
            using var frame = await remote.ReceiveAsync().WaitAsync(TestTimeout);
            Assert.True(MessageFramer.TryReadFrameHeader(frame.Memory, out var messageId, out var type));
            sawWritten |= type == written && messageId != 99;
            if (messageId == 99)
            {
                break;
            }
        }

        Assert.True(sawWritten);
        Assert.True(peer.IsConnected);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Ending_the_connection_during_a_response_write_ends_the_peer_quietly(bool halfClose)
    {
        await using var pair = await TcpSendTestPair.CreateAsync();
        await using var peer = RpcPeer.Over(pair.Connection, Serializer).Provide(new WorkDispatcher());
        var disconnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        peer.Disconnected += (_, _) => disconnected.TrySetResult();
        var dispatchErrors = new ConcurrentQueue<Exception>();
        peer.DispatchError += (_, args) => dispatchErrors.Enqueue(args.Error);
        peer.Start();
        await using var remote = new TcpConnection(pair.Peer);
        await StallWriteAsync(pair, remote, "Download");

        if (halfClose)
        {
            pair.Peer.Client.Shutdown(SocketShutdown.Send);
            await disconnected.Task.WaitAsync(TestTimeout);
        }

        await peer.DisposeAsync().AsTask().WaitAsync(TestTimeout);

        Assert.Empty(dispatchErrors);
    }

    private static async Task StallWriteAsync(TcpSendTestPair pair, TcpConnection remote, string method)
    {
        for (var id = 1; id <= HeldCalls; id++)
        {
            await SendRequestAsync(remote, id, method);
        }

        if (method == "Stream")
        {
            await GrantStreamCreditAsync(remote);
        }

        // A large frame passes through the socket buffers of a remote that does not read only in part.
        var channel = (IValidatedSerialFrameChannel)pair.Connection;
        using var limit = new CancellationTokenSource(TestTimeout);
        for (var stalledChecks = 0; stalledChecks < 10;)
        {
            await Task.Delay(20, limit.Token);
            stalledChecks = channel.HasWriteInProgress ? stalledChecks + 1 : 0;
        }
    }

    private static async Task GrantStreamCreditAsync(TcpConnection remote)
    {
        for (var id = 1; id <= HeldCalls; id++)
        {
            using var response = await remote.ReceiveAsync().WaitAsync(TestTimeout);
            Assert.True(MessageFramer.TryReadFrameHeader(response.Memory, out _, out var type));
            Assert.Equal(MessageType.Response, type);
        }

        for (var id = 1; id <= HeldCalls; id++)
        {
            var count = new byte[sizeof(int)];
            BinaryPrimitives.WriteInt32LittleEndian(count, 4);
            using var credit = MessageFramer.FrameToPayload(id, MessageType.StreamCredit, count);
            await remote.SendAsync(credit.Memory);
        }
    }

    private static async Task SendRequestAsync(TcpConnection remote, int messageId, string method)
    {
        using var frame = MessageFramer.FrameMessage(
            Serializer,
            messageId,
            MessageType.Request,
            new RpcRequest { MessageId = messageId, ServiceName = "Work", MethodName = method },
            ReadOnlySpan<byte>.Empty);
        await remote.SendAsync(frame.Memory);
    }

    private sealed class WorkDispatcher : IServiceDispatcher
    {
        private static readonly byte[] Large = new byte[12 * 1024 * 1024];

        public string ServiceName => "Work";

        public Task DispatchAsync(
            string method,
            ReadOnlyMemory<byte> payload,
            ISerializer serializer,
            IInstanceRegistry registry,
            IBufferWriter<byte> output,
            CancellationToken ct = default)
        {
            serializer.Serialize(output, method == "Small" ? [] : Large);
            return Task.CompletedTask;
        }

        public Task DispatchAsync(
            string method,
            ReadOnlyMemory<byte> payload,
            ISerializer serializer,
            IInstanceRegistry registry,
            IBufferWriter<byte> output,
            IRpcStreamingContext streaming,
            CancellationToken ct = default)
        {
            if (method != "Stream")
            {
                return DispatchAsync(method, payload, serializer, registry, output, ct);
            }

            streaming.SetResponse(ItemsAsync());
            return Task.CompletedTask;
        }

        private static async IAsyncEnumerable<byte[]> ItemsAsync([EnumeratorCancellation] CancellationToken ct = default)
        {
            while (true)
            {
                yield return Large;
                await Task.Delay(1, ct);
            }
        }
    }
}
