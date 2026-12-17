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
/// Handlers that read a stream argument only partly and return without disposing it — the shape generated
/// dispatchers produce — must not leak the peer's inbound stream budget: whatever the abandoned reader still holds
/// (a partly read chunk, a pipe pump parked on a pipe nobody reads) is returned when the request ends, so later
/// streams on the same peer keep flowing.
/// </summary>
public sealed class InboundStreamAbandonedReaderPeerTests
{
    // Below one frame, so every chunk is granted on demand and leaked bytes would soon block all further credit.
    private const long Bound = 1024 * 1024;

    // Above the pipe's pause threshold, so a Peek handler's pump parks in FlushAsync holding its chunk.
    private const int ChunkBytes = 256 * 1024;
    private const int Calls = 20;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task Partly_read_streams_and_abandoned_pipes_return_their_bytes_and_later_streams_still_flow()
    {
        var (clientConnection, serverConnection) = InMemoryPipe.CreateConnectionPair();
        await using var client = new RawStreamClient(clientConnection);
        await using var server = RpcPeer
            .Over(serverConnection, RawStreamClient.Serializer, Options())
            .Provide(new AbandoningStreamDispatcher())
            .Start();
        var violations = new ConcurrentQueue<string>();
        server.ProtocolError += (_, e) => violations.Enqueue(e.Message);

        for (var call = 1; call <= Calls; call++)
        {
            var streamId = 100 + call;
            var peek = call % 2 == 0;
            await client.SendRequestAsync(call, AbandoningStreamDispatcher.Name, peek ? "Peek" : "Header", streamId, Binary(streamId));
            await WaitForAsync(client, MessageType.StreamCredit, streamId);
            await client.SendChunkAsync(streamId, ChunkBytes);

            Assert.Equal(peek ? ChunkBytes : 16, await ReadResultAsync(client, call));
            await WaitUntilAsync(() => server.InboundStreamReservedBytes == 0);
        }

        const int UploadId = 500;
        await client.SendRequestAsync(Calls + 1, AbandoningStreamDispatcher.Name, "Upload", UploadId, Binary(UploadId));
        await WaitForAsync(client, MessageType.StreamCredit, UploadId);
        await client.SendChunkAsync(UploadId, 1000);
        await client.SendCompleteAsync(UploadId);

        Assert.Equal(1000, await ReadResultAsync(client, Calls + 1));
        await WaitUntilAsync(() => server.InboundStreamReservedBytes == 0);
        Assert.Empty(violations);
    }

    [Fact]
    public async Task A_generated_handler_that_reads_only_a_header_returns_its_streams_bytes()
    {
        var serializer = new MessagePackRpcSerializer();
        var (clientConnection, serverConnection) = InMemoryPipe.CreateConnectionPair();
        await using var server = RpcPeer
            .Over(serverConnection, serializer, Options())
            .Provide<IGeneratedStreamingService>(new HeaderOnlyService())
            .Start();
        await using var client = RpcPeer.Over(clientConnection, serializer, new RpcPeerOptions { RequestTimeout = Timeout }).Start();
        var proxy = client.Get<IGeneratedStreamingService>();

        for (var call = 0; call < Calls; call++)
        {
            Assert.Equal(16, await proxy.UploadBytesAsync(new MemoryStream(new byte[2 * ChunkBytes])).WaitAsync(Timeout));
            await WaitUntilAsync(() => server.InboundStreamReservedBytes == 0);
        }
    }

    private static RpcPeerOptions Options() =>
        new() { RequestTimeout = Timeout, MaxInboundStreamBufferedBytes = Bound };

    private static RpcStreamHandle Binary(int id) => new(id, RpcStreamKind.Binary);

    private static async Task<byte[]> WaitForAsync(RawStreamClient client, MessageType type, int id)
    {
        while (true)
        {
            var frame = await client.WaitForAsync(type, Timeout)
                ?? throw new TimeoutException($"No {type} frame for {id}.");
            if (frame.Id == id)
            {
                return frame.Frame;
            }
        }
    }

    private static async Task<int> ReadResultAsync(RawStreamClient client, int messageId)
    {
        var response = await WaitForAsync(client, MessageType.Response, messageId);
        Assert.True(MessageFramer.TryReadFrame(response, out _, out _, out _, out var payload));
        return RawStreamClient.Serializer.Deserialize<int>(payload);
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
