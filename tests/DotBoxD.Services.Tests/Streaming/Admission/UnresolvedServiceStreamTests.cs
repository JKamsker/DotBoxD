using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using DotBoxD.Codecs.MessagePack;
using DotBoxD.Services.Diagnostics;
using DotBoxD.Services.Exceptions;
using DotBoxD.Services.Peer;
using DotBoxD.Services.Protocol;
using DotBoxD.Services.Streaming.Core;
using DotBoxD.Services.Tests.GeneratedFixtures;
using DotBoxD.Services.Tests.Support;
using Xunit;

namespace DotBoxD.Services.Tests.Streaming.Admission;

/// <summary>
/// A call with stream arguments to a service the peer does not provide gets the not-found error, and its streams
/// are never registered. The caller starts its stream pumps as soon as the request is sent, so an empty or failing
/// source's terminal frame (sent without credit) reaches the peer anyway: it must be consumed silently, not counted
/// as a protocol violation that disconnects a well-behaved caller. Stream data sent there is still a violation,
/// since no credit was ever granted.
/// </summary>
public sealed class UnresolvedServiceStreamTests
{
    private const int Calls = 20;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan Quiet = TimeSpan.FromMilliseconds(300);

    public static TheoryData<string> Sources => new() { "empty", "throwing", "pending" };

    [Theory]
    [MemberData(nameof(Sources))]
    public async Task Stream_arguments_to_an_unknown_service_are_no_violation_and_leave_nothing_behind(string source)
    {
        var serializer = new MessagePackRpcSerializer();
        var (clientConnection, serverConnection) = InMemoryPipe.CreateConnectionPair();
        await using var server = RpcPeer
            .Over(serverConnection, serializer, new RpcPeerOptions
            {
                RequestTimeout = Timeout,
                MaxInboundStreamBufferedBytes = 64L * 1024 * 1024,
                MaxProtocolErrorsPerSecond = 1,
            })
            .Start();
        var violations = new ConcurrentQueue<string>();
        server.ProtocolError += (_, e) => violations.Enqueue(e.Message);
        await using var client = RpcPeer.Over(clientConnection, serializer, new RpcPeerOptions { RequestTimeout = Timeout }).Start();
        var proxy = client.Get<IGeneratedStreamingService>();

        for (var call = 0; call < Calls; call++)
        {
            var (bytes, items) = Arguments(source);
            var error = await Assert.ThrowsAsync<RemoteServiceException>(() => proxy.UploadAsync(bytes, items).WaitAsync(Timeout));
            Assert.Equal(RpcErrorTypes.ServiceNotFound, error.RemoteExceptionType);
        }

        await Task.Delay(Quiet);
        await WaitUntilAsync(() => server.CanceledInboundStreamCount == 0);
        Assert.Empty(violations);
        Assert.True(server.IsConnected);
        Assert.Equal(0, server.InboundStreamReservedBytes);
    }

    [Fact]
    public async Task Data_sent_to_a_stream_of_an_unknown_service_is_still_a_violation()
    {
        var (clientConnection, serverConnection) = InMemoryPipe.CreateConnectionPair();
        await using var client = new RawStreamClient(clientConnection);
        await using var server = RpcPeer
            .Over(serverConnection, RawStreamClient.Serializer, new RpcPeerOptions { RequestTimeout = Timeout })
            .Start();
        var violations = new ConcurrentQueue<string>();
        server.ProtocolError += (_, e) => violations.Enqueue(e.Message);

        await client.SendRequestAsync(1, "Unknown", "Upload", 0, Binary(11), Binary(12));
        Assert.Equal(11, (await client.WaitForAsync(MessageType.StreamCancel, Timeout))?.Id);
        Assert.Equal(12, (await client.WaitForAsync(MessageType.StreamCancel, Timeout))?.Id);
        Assert.Equal(1, (await client.WaitForAsync(MessageType.Error, Timeout))?.Id);

        await client.SendCompleteAsync(11);
        await client.SendChunkAsync(12, 1000);
        await client.SendCompleteAsync(12);

        await WaitUntilAsync(() => server.CanceledInboundStreamCount == 0);
        Assert.Equal(RpcStreamManager.StreamCreditExceededMessage, Assert.Single(violations));
    }

    private static (Stream Bytes, IAsyncEnumerable<int> Items) Arguments(string source) => source switch
    {
        "empty" => (new MemoryStream(), EmptyAsync()),
        "throwing" => (new ThrowingStream(), ThrowingAsync()),
        _ => (new MemoryStream(new byte[64 * 1024]), PendingAsync()),
    };

    private static async IAsyncEnumerable<int> EmptyAsync()
    {
        await Task.Yield();
        yield break;
    }

    private static async IAsyncEnumerable<int> ThrowingAsync()
    {
        await Task.Yield();
        throw new InvalidOperationException("source failed");
#pragma warning disable CS0162 // Unreachable code: the iterator needs a yield to be one.
        yield break;
#pragma warning restore CS0162
    }

    // Has an item ready, so its pump waits for credit that a not-found request never grants.
    private static async IAsyncEnumerable<int> PendingAsync([EnumeratorCancellation] CancellationToken ct = default)
    {
        yield return 1;
        await Task.Delay(Timeout, ct);
    }

    private static RpcStreamHandle Binary(int id) => new(id, RpcStreamKind.Binary);

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(Timeout);
        while (!condition())
        {
            await Task.Delay(10, timeout.Token);
        }
    }

    private sealed class ThrowingStream : MemoryStream
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            throw new IOException("source failed");

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            throw new IOException("source failed");

        public override int Read(byte[] buffer, int offset, int count) => throw new IOException("source failed");
    }
}
