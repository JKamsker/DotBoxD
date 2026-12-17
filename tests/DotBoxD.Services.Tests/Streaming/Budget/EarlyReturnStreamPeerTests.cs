using System.Collections.Concurrent;
using DotBoxD.Codecs.MessagePack;
using DotBoxD.Services.Peer;
using DotBoxD.Services.Protocol;
using DotBoxD.Services.Tests.GeneratedFixtures;
using DotBoxD.Services.Tests.Streaming.Admission;
using DotBoxD.Services.Tests.Support;
using Xunit;

namespace DotBoxD.Services.Tests.Streaming.Budget;

/// <summary>
/// A handler that returns before reading its stream argument to the end is normal. Ending its request must tell the
/// sender to stop (StreamCancel, before the response, while the sender is still tracked) and quietly consume what
/// the sender already had credit for and its terminal frame; otherwise a peer limiting protocol errors would
/// disconnect a well-behaved caller of such a handler.
/// </summary>
public sealed class EarlyReturnStreamPeerTests
{
    private const int Calls = 50;
    private const int ChunkBytes = 64 * 1024;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan Quiet = TimeSpan.FromMilliseconds(300);

    public static TheoryData<long?> Bounds => new() { null, 64L * 1024 * 1024 };

    [Theory]
    [MemberData(nameof(Bounds))]
    public async Task Data_and_the_terminal_frame_sent_with_credit_after_an_early_return_are_no_violation(long? bound)
    {
        var (clientConnection, serverConnection) = InMemoryPipe.CreateConnectionPair();
        await using var client = new RawStreamClient(clientConnection);
        await using var server = RpcPeer
            .Over(serverConnection, RawStreamClient.Serializer, Options(bound))
            .Provide(new AbandoningStreamDispatcher())
            .Start();
        var violations = ObserveViolations(server);

        for (var call = 1; call <= Calls; call++)
        {
            var streamId = 100 + call;
            await client.SendRequestAsync(call, AbandoningStreamDispatcher.Name, "Header", streamId, Binary(streamId));
            await WaitForAsync(client, MessageType.StreamCredit, streamId);
            await client.SendChunkAsync(streamId, ChunkBytes);

            // The handler read a header and returned: the stream is canceled before the call is answered (waiting
            // for one frame type drops the others, so a response sent first would be missed below).
            await WaitForAsync(client, MessageType.StreamCancel, streamId);
            await WaitForAsync(client, MessageType.Response, call);

            // What was already sent with the credit it held, then the terminal frame the cancel asks for.
            await client.SendChunkAsync(streamId, ChunkBytes);
            await client.SendCompleteAsync(streamId);
        }

        await WaitUntilAsync(() => server.CanceledInboundStreamCount == 0);
        await Task.Delay(Quiet);
        Assert.Empty(violations);
        Assert.True(server.IsConnected);
        Assert.Equal(0, server.InboundStreamReservedBytes);
    }

    [Theory]
    [MemberData(nameof(Bounds))]
    public async Task A_generated_caller_of_an_early_returning_handler_stays_connected_and_leaves_nothing_behind(long? bound)
    {
        var serializer = new MessagePackRpcSerializer();
        var (clientConnection, serverConnection) = InMemoryPipe.CreateConnectionPair();
        await using var server = RpcPeer
            .Over(serverConnection, serializer, Options(bound))
            .Provide<IGeneratedStreamingService>(new HeaderOnlyService())
            .Start();
        var violations = ObserveViolations(server);
        await using var client = RpcPeer.Over(clientConnection, serializer, new RpcPeerOptions { RequestTimeout = Timeout }).Start();
        var proxy = client.Get<IGeneratedStreamingService>();

        for (var call = 0; call < Calls; call++)
        {
            Assert.Equal(16, await proxy.UploadBytesAsync(new MemoryStream(new byte[16 * ChunkBytes])).WaitAsync(Timeout));
        }

        await WaitUntilAsync(() => server.CanceledInboundStreamCount == 0);
        await Task.Delay(Quiet);
        Assert.Empty(violations);
        Assert.True(server.IsConnected);
        Assert.Equal(0, server.CanceledInboundStreamCount);
        Assert.Equal(0, server.InboundStreamReservedBytes);
        Assert.Equal(16, await proxy.UploadBytesAsync(new MemoryStream(new byte[ChunkBytes])).WaitAsync(Timeout));
    }

    private static RpcPeerOptions Options(long? bound) => new()
    {
        RequestTimeout = Timeout,
        MaxInboundStreamBufferedBytes = bound,
        MaxProtocolErrorsPerSecond = 1,
    };

    private static ConcurrentQueue<string> ObserveViolations(RpcPeer peer)
    {
        var violations = new ConcurrentQueue<string>();
        peer.ProtocolError += (_, e) => violations.Enqueue(e.Message);
        return violations;
    }

    private static RpcStreamHandle Binary(int id) => new(id, RpcStreamKind.Binary);

    private static async Task WaitForAsync(RawStreamClient client, MessageType type, int id)
    {
        while (true)
        {
            var frame = await client.WaitForAsync(type, Timeout) ?? throw new TimeoutException($"No {type} frame for {id}.");
            if (frame.Id == id)
            {
                return;
            }
        }
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(Timeout);
        while (!condition())
        {
            await Task.Delay(10, timeout.Token);
        }
    }

    private sealed class HeaderOnlyService : IGeneratedStreamingService
    {
        public IAsyncEnumerable<int> Numbers(CancellationToken ct = default) => throw new NotSupportedException();

        public Task<IAsyncEnumerable<int>> NumbersAsync(CancellationToken ct = default) =>
            throw new NotSupportedException();

        public async Task<int> UploadBytesAsync(Stream bytes, CancellationToken ct = default) =>
            await bytes.ReadAsync(new byte[16], ct);

        public Task<int> UploadAsync(Stream bytes, IAsyncEnumerable<int> items, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public IAsyncEnumerable<int> StreamUploadAsync(
            Stream bytes,
            IAsyncEnumerable<int> items,
            CancellationToken ct = default) =>
            throw new NotSupportedException();
    }
}
