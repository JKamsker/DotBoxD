using System.Runtime.CompilerServices;
using DotBoxD.Codecs.MessagePack;
using DotBoxD.Services.Peer;
using DotBoxD.Services.Tests.GeneratedFixtures;
using DotBoxD.Services.Tests.Support;
using Xunit;

namespace DotBoxD.Services.Tests.Streaming.Budget;

/// <summary>
/// Normal generated streaming — binary and item arguments, mixed arguments read one after another, and response
/// streams — must work unchanged with no bound, with the plugin-sized bound, and even with a bound below one
/// frame (one chunk in flight per peer), on both the calling and the providing peer.
/// </summary>
public sealed class InboundStreamBudgetPeerTests
{
    private const int UploadBytes = 3 * 1024 * 1024 + 123;
    private const int ItemCount = 200;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    [Theory]
    [InlineData(null)]
    [InlineData(64L * 1024 * 1024)]
    [InlineData(1024L)]
    public async Task Generated_streaming_round_trips_intact_within_the_bound(long? bound)
    {
        var serializer = new MessagePackRpcSerializer();
        var (clientConnection, serverConnection) = InMemoryPipe.CreateConnectionPair();
        await using var server = RpcPeer
            .Over(serverConnection, serializer, Options(bound))
            .Provide<IGeneratedStreamingService>(new ChecksumStreamingService())
            .Start();
        await using var client = RpcPeer.Over(clientConnection, serializer, Options(bound)).Start();
        var proxy = client.Get<IGeneratedStreamingService>();
        var bytes = Pattern(UploadBytes);
        var expectedBytes = ChecksumStreamingService.Checksum(17, bytes);
        var expectedMixed = ChecksumStreamingService.Fold(expectedBytes, Enumerable.Range(1, ItemCount));

        Assert.Equal(expectedBytes, await proxy.UploadBytesAsync(new MemoryStream(bytes)).WaitAsync(Timeout));
        Assert.Equal(
            expectedMixed,
            await proxy.UploadAsync(new MemoryStream(bytes), Items(ItemCount)).WaitAsync(Timeout));

        var echoed = await CollectAsync(proxy.StreamUploadAsync(new MemoryStream(bytes), Items(ItemCount)));
        Assert.Equal(expectedBytes, echoed[0]);
        Assert.Equal(Enumerable.Range(1, ItemCount).Select(item => item * 2), echoed.Skip(1));
        Assert.Equal(Enumerable.Range(1, 50), await CollectAsync(proxy.Numbers()));
    }

    private static RpcPeerOptions Options(long? bound) =>
        new() { RequestTimeout = Timeout, MaxInboundStreamBufferedBytes = bound };

    private static byte[] Pattern(int length)
    {
        var bytes = new byte[length];
        for (var i = 0; i < bytes.Length; i++)
        {
            bytes[i] = (byte)(i * 7 + (i >> 11));
        }

        return bytes;
    }

    private static async IAsyncEnumerable<int> Items(int count, [EnumeratorCancellation] CancellationToken ct = default)
    {
        for (var i = 1; i <= count; i++)
        {
            ct.ThrowIfCancellationRequested();
            await Task.Yield();
            yield return i;
        }
    }

    private static async Task<List<int>> CollectAsync(IAsyncEnumerable<int> items)
    {
        using var cts = new CancellationTokenSource(Timeout);
        var collected = new List<int>();
        await foreach (var item in items.WithCancellation(cts.Token))
        {
            collected.Add(item);
        }

        return collected;
    }

    private sealed class ChecksumStreamingService : IGeneratedStreamingService
    {
        public static int Checksum(int seed, ReadOnlySpan<byte> bytes)
        {
            var hash = seed;
            foreach (var value in bytes)
            {
                hash = unchecked((hash * 31) + value);
            }

            return hash;
        }

        public static int Fold(int seed, IEnumerable<int> items) =>
            items.Aggregate(seed, static (hash, item) => unchecked((hash * 31) + item));

        public async IAsyncEnumerable<int> Numbers([EnumeratorCancellation] CancellationToken ct = default)
        {
            for (var i = 1; i <= 50; i++)
            {
                await Task.Yield();
                yield return i;
            }
        }

        public Task<IAsyncEnumerable<int>> NumbersAsync(CancellationToken ct = default) =>
            Task.FromResult(Numbers(ct));

        public Task<int> UploadBytesAsync(Stream bytes, CancellationToken ct = default) => ReadAsync(bytes, ct);

        public async Task<int> UploadAsync(Stream bytes, IAsyncEnumerable<int> items, CancellationToken ct = default)
        {
            var hash = await ReadAsync(bytes, ct);
            await foreach (var item in items.WithCancellation(ct))
            {
                hash = unchecked((hash * 31) + item);
            }

            return hash;
        }

        public async IAsyncEnumerable<int> StreamUploadAsync(
            Stream bytes,
            IAsyncEnumerable<int> items,
            [EnumeratorCancellation] CancellationToken ct = default)
        {
            yield return await ReadAsync(bytes, ct);
            await foreach (var item in items.WithCancellation(ct))
            {
                yield return item * 2;
            }
        }

        private static async Task<int> ReadAsync(Stream bytes, CancellationToken ct)
        {
            var hash = 17;
            var buffer = new byte[8192];
            int read;
            while ((read = await bytes.ReadAsync(buffer, ct)) > 0)
            {
                hash = Checksum(hash, buffer.AsSpan(0, read));
            }

            return hash;
        }
    }
}
