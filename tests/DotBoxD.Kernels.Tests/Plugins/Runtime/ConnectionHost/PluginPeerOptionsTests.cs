using System.Runtime.CompilerServices;
using DotBoxD.Plugins;
using DotBoxD.Pushdown.Services;
using DotBoxD.Services.Attributes;
using DotBoxD.Services.Exceptions;
using DotBoxD.Services.Peer;
using DotBoxD.Services.Testing;
using DotBoxD.Services.Transport;

namespace DotBoxD.Kernels.Tests.Plugins;

// The plugin boundary profile is public (PluginPeerOptions.CreateDefault) so a host can run it by hand or change one
// limit without restating the rest, and it bounds inbound stream count and stream memory: an untrusted plugin could
// otherwise park up to 1024 streams x 4 frames x 16 MiB of host memory behind slow or queued calls.
public sealed class PluginPeerOptionsTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    [Fact]
    public void CreateDefault_returns_the_bounded_plugin_profile()
    {
        var options = PluginPeerOptions.CreateDefault();

        Assert.Equal(System.Threading.Timeout.InfiniteTimeSpan, options.RequestTimeout);
        Assert.False(options.DisableInboundRequestCancellation);
        Assert.Equal(RpcPeerOptions.DefaultInboundQueueCapacity, options.InboundQueueCapacity);
        Assert.Equal(RpcPeerOptions.DefaultMaxInboundBytes, options.MaxInboundBytes);
        Assert.Equal(64, options.MaxConcurrentInboundDispatch);
        Assert.Equal(TimeSpan.FromSeconds(5), options.InboundDrainTimeout);
        Assert.Equal(64 * 1024, options.MaxInboundDecodedElements);
        Assert.Equal(256, options.MaxProtocolErrorsPerSecond);
        Assert.Equal(4, options.MaxInboundStreamsPerRequest);
        Assert.Equal(16, options.MaxInboundStreamsPerPeer);
        Assert.Equal(64L * 1024 * 1024, options.MaxInboundStreamBufferedBytes);
    }

    [Fact]
    public void CreateDefault_returns_a_fresh_instance_each_call()
    {
        Assert.NotSame(PluginPeerOptions.CreateDefault(), PluginPeerOptions.CreateDefault());
    }

    [Fact]
    public void A_host_can_change_one_limit_and_keep_the_rest_of_the_profile()
    {
        var profile = PluginPeerOptions.CreateDefault();

        var options = new RpcPeerOptions(profile) { MaxConcurrentInboundDispatch = 8 };

        Assert.Equal(8, options.MaxConcurrentInboundDispatch);
        Assert.Equal(profile.MaxInboundStreamsPerRequest, options.MaxInboundStreamsPerRequest);
        Assert.Equal(profile.MaxInboundStreamsPerPeer, options.MaxInboundStreamsPerPeer);
        Assert.Equal(profile.MaxInboundStreamBufferedBytes, options.MaxInboundStreamBufferedBytes);
        Assert.Equal(profile.MaxInboundDecodedElements, options.MaxInboundDecodedElements);
        Assert.Equal(profile.MaxProtocolErrorsPerSecond, options.MaxProtocolErrorsPerSecond);
        Assert.Equal(profile.InboundDrainTimeout, options.InboundDrainTimeout);
    }

    [Fact]
    public async Task The_default_host_streams_within_the_profile_and_rejects_more_streams_than_it_allows()
    {
        var (serverChannel, clientChannel) = InMemoryRpcChannel.CreatePair();
        using var server = PluginServer.Create();

        await using var host = await PluginConnectionHost<object>.StartAsync(
            server,
            new SingleConnectionServerTransport(serverChannel, ownsConnection: true),
            (peer, _) =>
            {
                peer.Provide<IPluginStreamProbe>(new StreamProbe());
                return new object();
            });
        await using var session = await RpcMessagePackIpc.ConnectAsync(
            new SingleConnectionTransport(clientChannel, ownsConnection: true),
            new RpcPeerOptions { RequestTimeout = Timeout });
        var proxy = session.Get<IPluginStreamProbe>();

        Assert.Equal(4 * 5050, await proxy.SumFourAsync(Items(), Items(), Items(), Items()).WaitAsync(Timeout));

        var rejected = await Assert.ThrowsAsync<RemoteServiceException>(
            () => proxy.SumFiveAsync(Items(), Items(), Items(), Items(), Items()).WaitAsync(Timeout));
        Assert.Contains("maximum is 4", rejected.Message, StringComparison.Ordinal);

        // A rejected declaration is a protocol error, not a broken connection.
        Assert.Equal(4 * 5050, await proxy.SumFourAsync(Items(), Items(), Items(), Items()).WaitAsync(Timeout));
    }

    private static async IAsyncEnumerable<int> Items([EnumeratorCancellation] CancellationToken ct = default)
    {
        for (var i = 1; i <= 100; i++)
        {
            ct.ThrowIfCancellationRequested();
            await Task.Yield();
            yield return i;
        }
    }

    private sealed class StreamProbe : IPluginStreamProbe
    {
        public async Task<int> SumFourAsync(
            IAsyncEnumerable<int> a,
            IAsyncEnumerable<int> b,
            IAsyncEnumerable<int> c,
            IAsyncEnumerable<int> d,
            CancellationToken ct = default) =>
            await SumAsync(a, ct) + await SumAsync(b, ct) + await SumAsync(c, ct) + await SumAsync(d, ct);

        public async Task<int> SumFiveAsync(
            IAsyncEnumerable<int> a,
            IAsyncEnumerable<int> b,
            IAsyncEnumerable<int> c,
            IAsyncEnumerable<int> d,
            IAsyncEnumerable<int> e,
            CancellationToken ct = default) =>
            await SumFourAsync(a, b, c, d, ct) + await SumAsync(e, ct);

        private static async Task<int> SumAsync(IAsyncEnumerable<int> items, CancellationToken ct)
        {
            var sum = 0;
            await foreach (var item in items.WithCancellation(ct))
            {
                sum += item;
            }

            return sum;
        }
    }
}

[RpcService]
public interface IPluginStreamProbe
{
    Task<int> SumFourAsync(
        IAsyncEnumerable<int> a,
        IAsyncEnumerable<int> b,
        IAsyncEnumerable<int> c,
        IAsyncEnumerable<int> d,
        CancellationToken ct = default);

    Task<int> SumFiveAsync(
        IAsyncEnumerable<int> a,
        IAsyncEnumerable<int> b,
        IAsyncEnumerable<int> c,
        IAsyncEnumerable<int> d,
        IAsyncEnumerable<int> e,
        CancellationToken ct = default);
}
