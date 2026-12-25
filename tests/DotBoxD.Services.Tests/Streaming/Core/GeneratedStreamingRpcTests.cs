using System.Runtime.CompilerServices;
using DotBoxD.Capabilities;
using DotBoxD.Codecs.MessagePack;
using DotBoxD.Services.Diagnostics;
using DotBoxD.Services.Exceptions;
using DotBoxD.Services.Peer;
using DotBoxD.Services.Tests.GeneratedFixtures;
using DotBoxD.Services.Tests.Support;
using Xunit;

namespace DotBoxD.Services.Tests.Streaming.Core;

public sealed class GeneratedStreamingRpcTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task ReplacingSharedPolicyCancelsTheLiveResponseProducer()
    {
        var store = new CapabilityPolicyStore();
        var identity = new PluginIdentity("stream", "1");
        var policy = store.Publish(identity, [new("stream.read")], [new("stream.read", nameof(IGeneratedStreamingService), ["Numbers"])]);
        using var lease = store.OpenSession(identity);
        var service = new GeneratedStreamingService();
        var serializer = new MessagePackRpcSerializer();
        var (left, right) = InMemoryPipe.CreateConnectionPair();
        await using var server = RpcPeer.Over(left, serializer, new RpcPeerOptions
        {
            InboundCapabilitySession = lease.Session,
            InboundCapabilityPolicy = policy,
            InboundCapabilityResolver = static (_, _, _) => "stream.read"
        }).Provide<IGeneratedStreamingService>(service).Start();
        await using var client = RpcPeer.Over(right, serializer).Start();
        await using var enumerator = client.Get<IGeneratedStreamingService>().Numbers().GetAsyncEnumerator();
        Assert.True(await enumerator.MoveNextAsync().AsTask().WaitAsync(Timeout));
        store.Publish(identity, [], []);
        await service.NumbersCancelled.Task.WaitAsync(Timeout);
        Assert.True(lease.CancellationToken.IsCancellationRequested);
    }

    [Fact]
    public async Task ResponseStreamAdmittedBeforeGrantExpiryIsCancelledAtExpiry()
    {
        var identity = new PluginIdentity("expiring", "1");
        var expiresAt = DateTimeOffset.UtcNow.AddMilliseconds(750);
        var policy = new CapabilityPolicy(identity, 1, [new("stream.read")],
            [new("stream.read", nameof(IGeneratedStreamingService), ["Numbers"], expiresAt)]);
        var service = new GeneratedStreamingService();
        var serializer = new MessagePackRpcSerializer();
        var (left, right) = InMemoryPipe.CreateConnectionPair();
        await using var server = RpcPeer.Over(left, serializer, new RpcPeerOptions
        {
            InboundCapabilitySession = new CapabilitySession(identity, 1),
            InboundCapabilityPolicy = policy,
            InboundCapabilityResolver = static (_, _, _) => "stream.read",
            DisableInboundRequestCancellation = true
        }).Provide<IGeneratedStreamingService>(service).Start();
        await using var client = RpcPeer.Over(right, serializer).Start();
        await using var enumerator = client.Get<IGeneratedStreamingService>().Numbers().GetAsyncEnumerator();

        Assert.True(await enumerator.MoveNextAsync().AsTask().WaitAsync(Timeout));
        Assert.False(service.NumbersCancelled.Task.IsCompleted);
        await service.NumbersCancelled.Task.WaitAsync(Timeout);

        // The producer stays live until the grant expires, then the request token cancels it.
        Assert.True(DateTimeOffset.UtcNow >= expiresAt.AddMilliseconds(-50));

        // The caller is told why the stream ended instead of waiting for more items.
        var error = await Assert.ThrowsAsync<RemoteServiceException>(
            () => enumerator.MoveNextAsync().AsTask().WaitAsync(Timeout));
        Assert.Equal(RpcErrorTypes.CapabilityDenied, error.RemoteExceptionType);
    }

    [Fact]
    public async Task GeneratedProxyAndDispatcher_StreamResponsesAndArguments()
    {
        var service = new GeneratedStreamingService();
        var serializer = new MessagePackRpcSerializer();
        var (clientConnection, serverConnection) = InMemoryPipe.CreateConnectionPair();
        await using var server = RpcPeer
            .Over(serverConnection, serializer, new RpcPeerOptions { RequestTimeout = Timeout })
            .Provide<IGeneratedStreamingService>(service)
            .Start();
        await using var client = RpcPeer
            .Over(clientConnection, serializer, new RpcPeerOptions { RequestTimeout = Timeout })
            .Start();
        var proxy = client.Get<IGeneratedStreamingService>();

        await using var enumerator = proxy.Numbers().GetAsyncEnumerator();
        Assert.True(await enumerator.MoveNextAsync().AsTask().WaitAsync(Timeout));
        Assert.Equal(1, enumerator.Current);
        service.ReleaseNumbers();
        Assert.True(await enumerator.MoveNextAsync().AsTask().WaitAsync(Timeout));
        Assert.Equal(2, enumerator.Current);
        Assert.False(await enumerator.MoveNextAsync().AsTask().WaitAsync(Timeout));

        var taskWrapped = await proxy.NumbersAsync().WaitAsync(Timeout);
        await service.TaskWrappedNumbersInvoked.Task.WaitAsync(Timeout);
        var wrappedValues = new List<int>();
        using var taskWrappedEnumerationCts = new CancellationTokenSource(Timeout);
        await foreach (var item in taskWrapped.WithCancellation(taskWrappedEnumerationCts.Token))
        {
            wrappedValues.Add(item);
        }

        Assert.Equal(new[] { 3, 4 }, wrappedValues);

        await using var bytes = new MemoryStream(new byte[] { 5, 6, 7 });
        var byteOnlyUpload = await proxy.UploadBytesAsync(bytes).WaitAsync(Timeout);
        Assert.Equal(5 + 6 + 7, byteOnlyUpload);
        bytes.Position = 0;

        var uploaded = await proxy.UploadAsync(bytes, UploadItems()).WaitAsync(Timeout);

        Assert.Equal(5 + 6 + 7 + 10 + 20, uploaded);

        await using var lazyBytes = new MemoryStream(new byte[] { 1, 2 });
        var lazyUpload = proxy.StreamUploadAsync(lazyBytes, UploadItems());
        Assert.False(service.StreamUploadInvoked.Task.IsCompleted);

        var firstLazyValues = await ReadAllAsync(lazyUpload);
        Assert.Equal(new[] { 1 + 2 + 10 + 20 }, firstLazyValues);

        lazyBytes.Position = 0;
        var secondLazyValues = await ReadAllAsync(lazyUpload);
        Assert.Equal(new[] { 1 + 2 + 10 + 20 }, secondLazyValues);
        Assert.Equal(2, service.StreamUploadInvocationCount);
    }

    private static async IAsyncEnumerable<int> UploadItems(
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        yield return 10;
        await Task.Yield();
        ct.ThrowIfCancellationRequested();
        yield return 20;
    }

    private static async Task<List<int>> ReadAllAsync(IAsyncEnumerable<int> source)
    {
        using var cts = new CancellationTokenSource(Timeout);
        var values = new List<int>();
        await foreach (var item in source.WithCancellation(cts.Token))
        {
            values.Add(item);
        }

        return values;
    }

    private sealed class GeneratedStreamingService : IGeneratedStreamingService
    {
        private readonly TaskCompletionSource _numbersGate =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource TaskWrappedNumbersInvoked { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource StreamUploadInvoked { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int StreamUploadInvocationCount { get; private set; }

        public TaskCompletionSource NumbersCancelled { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void ReleaseNumbers() => _numbersGate.TrySetResult();

        public async IAsyncEnumerable<int> Numbers(
            [EnumeratorCancellation] CancellationToken ct = default)
        {
            try
            {
                yield return 1;
                await _numbersGate.Task.WaitAsync(ct).ConfigureAwait(false);
                yield return 2;
            }
            finally
            {
                if (ct.IsCancellationRequested)
                {
                    NumbersCancelled.TrySetResult();
                }
            }
        }

        public Task<IAsyncEnumerable<int>> NumbersAsync(CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            TaskWrappedNumbersInvoked.TrySetResult();
            return Task.FromResult(WrappedNumbers(ct));
        }

        public async Task<int> UploadBytesAsync(
            Stream bytes,
            CancellationToken ct = default)
        {
            var sum = 0;
            var buffer = new byte[4];
            int read;
            while ((read = await bytes.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
            {
                for (var i = 0; i < read; i++)
                {
                    sum += buffer[i];
                }
            }

            return sum;
        }

        public async Task<int> UploadAsync(
            Stream bytes,
            IAsyncEnumerable<int> items,
            CancellationToken ct = default)
        {
            var sum = await UploadBytesAsync(bytes, ct).ConfigureAwait(false);

            await foreach (var item in items.WithCancellation(ct).ConfigureAwait(false))
            {
                sum += item;
            }

            return sum;
        }

        public async IAsyncEnumerable<int> StreamUploadAsync(
            Stream bytes,
            IAsyncEnumerable<int> items,
            [EnumeratorCancellation] CancellationToken ct = default)
        {
            StreamUploadInvocationCount++;
            StreamUploadInvoked.TrySetResult();
            yield return await UploadAsync(bytes, items, ct).ConfigureAwait(false);
        }

        private static async IAsyncEnumerable<int> WrappedNumbers(
            [EnumeratorCancellation] CancellationToken ct = default)
        {
            yield return 3;
            await Task.Yield();
            ct.ThrowIfCancellationRequested();
            yield return 4;
        }
    }
}
