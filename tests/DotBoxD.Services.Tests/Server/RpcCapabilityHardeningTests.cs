using DotBoxD.Capabilities;
using DotBoxD.Codecs.MessagePack;
using DotBoxD.Services.Buffers;
using DotBoxD.Services.Diagnostics;
using DotBoxD.Services.Exceptions;
using DotBoxD.Services.Peer;
using DotBoxD.Services.Server;
using DotBoxD.Services.Tests.Coverage.Core;
using DotBoxD.Services.Tests.GeneratedFixtures;
using DotBoxD.Services.Tests.Support;
using DotBoxD.Services.Transport;
using Xunit;

namespace DotBoxD.Services.Tests.Server;

public sealed class RpcCapabilityHardeningTests
{
    private const string Root = nameof(ISubServiceLifecycleRoot);
    private const string NestedResource = Root + "/" + nameof(ISubServiceLifecycleChild);
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task NestedHandlesAuthorizeTheirStableParentScopedResource()
    {
        var identity = new PluginIdentity("nested", "1");
        var scoped = new CapabilityPolicy(identity, 1, [new("nested")],
            [new("nested", Root, ["CreateAsync"]), new("nested", NestedResource, ["PingAsync"])]);
        Assert.Equal(42, await PingThroughHandleAsync(scoped));

        var rootOnly = new CapabilityPolicy(identity, 1, [new("nested")],
            [new("nested", Root, ["CreateAsync", "PingAsync"])]);
        var denied = await Assert.ThrowsAsync<RemoteServiceException>(() => PingThroughHandleAsync(rootOnly));
        Assert.Equal(RpcErrorTypes.CapabilityDenied, denied.RemoteExceptionType);

        var parentWildcard = new CapabilityPolicy(identity, 1, [new("nested")],
            [new("nested", Root, ["CreateAsync"]), new("nested", Root + "/*", ["PingAsync"])]);
        Assert.Equal(42, await PingThroughHandleAsync(parentWildcard));
    }

    [Fact]
    public void ListenerRejectsSharedCapabilityStateInStaticOptions()
    {
        var identity = new PluginIdentity("shared", "1");
        var policy = new CapabilityPolicy(identity, 1, [], []);
        var serializer = new MessagePackRpcSerializer();

        Assert.Throws<ArgumentException>(() => RpcHost.Listen(new MultiConnectionServerTransport(), serializer,
            new RpcPeerOptions { InboundCapabilitySession = new CapabilitySession(identity, 1) }));
        Assert.Throws<ArgumentException>(() => RpcHost.Listen(new MultiConnectionServerTransport(), serializer,
            new RpcPeerOptions { InboundCapabilityPolicy = policy }));
        Assert.Throws<ArgumentException>(() => RpcHost.Listen(new MultiConnectionServerTransport(), serializer,
            new RpcPeerOptions { InboundCapabilityPolicy = policy }, (_, _) => new ValueTask<RpcPeerOptions>(new RpcPeerOptions())));
    }

    [Fact]
    public async Task ListenerBindsEachConnectionToItsOwnCapabilitySession()
    {
        var allowed = new PluginIdentity("allowed", "1");
        var denied = new PluginIdentity("denied", "1");
        var serializer = new MessagePackRpcSerializer();
        var transport = new MultiConnectionServerTransport();
        var factoryCalls = 0;
        await using var host = RpcHost.Listen(transport, serializer, hostOptions: null, (connection, _) =>
        {
            var identity = Interlocked.Increment(ref factoryCalls) == 1 ? allowed : denied;
            var grants = identity == allowed ? new[] { new CapabilityGrant("rpc.ping", Root, ["CreateAsync"]) } : [];
            return new ValueTask<RpcPeerOptions>(new RpcPeerOptions
            {
                InboundCapabilitySession = new CapabilitySession(identity, 1),
                InboundCapabilityPolicy = new CapabilityPolicy(identity, 1, [new("rpc.ping")], grants),
                InboundCapabilityResolver = static (_, _, _) => "rpc.ping"
            });
        }).ForEachPeer(peer => peer.ProvideSubServiceLifecycleRoot(new RootService()));
        await host.StartAsync();

        await using var first = await ConnectAsync(transport, serializer);
        _ = await first.Get<ISubServiceLifecycleRoot>().CreateAsync().WaitAsync(Timeout);
        await using var second = await ConnectAsync(transport, serializer);
        var failure = await Assert.ThrowsAsync<RemoteServiceException>(
            () => second.Get<ISubServiceLifecycleRoot>().CreateAsync().WaitAsync(Timeout));
        Assert.Equal(RpcErrorTypes.CapabilityDenied, failure.RemoteExceptionType);
        Assert.Equal(2, Volatile.Read(ref factoryCalls));
    }

    [Fact]
    public void AuthenticatedChannelRejectsPeerOptionsForAnotherSession()
    {
        var identity = new PluginIdentity("worker", "1");
        var channelSession = new CapabilitySession(identity, 1);
        var (left, _) = InMemoryPipe.CreateConnectionPair();
        var channel = new AuthenticatedChannel(left, channelSession);
        var serializer = new MessagePackRpcSerializer();

        Assert.Throws<ArgumentException>(() => RpcPeer.Over(channel, serializer,
            new RpcPeerOptions { InboundCapabilitySession = new CapabilitySession(new PluginIdentity("other", "1"), 1) }));
        Assert.Throws<ArgumentException>(() => RpcPeer.Over(channel, serializer,
            new RpcPeerOptions { InboundCapabilitySession = new CapabilitySession(identity, 2) }));
        _ = RpcPeer.Over(channel, serializer, new RpcPeerOptions { InboundCapabilitySession = channelSession });
    }

    [Fact]
    public async Task AuthenticatedChannelLendsItsSessionToAuthorizationConfiguredWithoutOne()
    {
        var identity = new PluginIdentity("worker", "1");
        var grants = new[] { new CapabilityGrant("rpc.ping", Root, ["CreateAsync"]) };
        Assert.NotNull(await CreateOverAuthenticatedChannelAsync(identity, new CapabilityPolicy(identity, 1, [new("rpc.ping")], grants)));

        // A policy written for another plugin still denies: the channel's session decides who is calling.
        var other = new PluginIdentity("other", "1");
        var denied = await Assert.ThrowsAsync<RemoteServiceException>(
            () => CreateOverAuthenticatedChannelAsync(identity, new CapabilityPolicy(other, 1, [new("rpc.ping")], grants)));
        Assert.Equal(RpcErrorTypes.CapabilityDenied, denied.RemoteExceptionType);
    }

    private static async Task<ISubServiceLifecycleChild> CreateOverAuthenticatedChannelAsync(PluginIdentity channelIdentity, CapabilityPolicy policy)
    {
        var serializer = new MessagePackRpcSerializer();
        var (left, right) = InMemoryPipe.CreateConnectionPair();
        await using var server = RpcPeer.Over(new AuthenticatedChannel(left, new CapabilitySession(channelIdentity, 1)), serializer, new RpcPeerOptions
        {
            InboundCapabilityPolicy = policy,
            InboundCapabilityResolver = static (_, _, _) => "rpc.ping"
        }).ProvideSubServiceLifecycleRoot(new RootService()).Start();
        await using var client = RpcPeer.Over(right, serializer).Start();
        return await client.Get<ISubServiceLifecycleRoot>().CreateAsync().WaitAsync(Timeout);
    }

    private static async Task<int> PingThroughHandleAsync(CapabilityPolicy policy)
    {
        var serializer = new MessagePackRpcSerializer();
        var (left, right) = InMemoryPipe.CreateConnectionPair();
        await using var server = RpcPeer.Over(left, serializer, new RpcPeerOptions
        {
            InboundCapabilitySession = new CapabilitySession(policy.Identity, policy.Version),
            InboundCapabilityPolicy = policy,
            InboundCapabilityResolver = static (_, _, _) => "nested"
        }).ProvideSubServiceLifecycleRoot(new RootService()).Start();
        await using var client = RpcPeer.Over(right, serializer).Start();
        var child = await client.Get<ISubServiceLifecycleRoot>().CreateAsync().WaitAsync(Timeout);
        return await child.PingAsync().WaitAsync(Timeout);
    }

    private static async Task<RpcPeer> ConnectAsync(MultiConnectionServerTransport transport, MessagePackRpcSerializer serializer)
    {
        var (client, server) = InMemoryPipe.CreateConnectionPair();
        transport.EnqueueConnection(server);
        await Task.Yield();
        return RpcPeer.Over(client, serializer, new RpcPeerOptions { RequestTimeout = Timeout }).Start();
    }

    private sealed class AuthenticatedChannel(IRpcChannel inner, CapabilitySession session) : IAuthenticatedRpcChannel
    {
        public CapabilitySession? AuthenticatedSession => session;
        public bool IsConnected => inner.IsConnected;
        public string RemoteEndpoint => inner.RemoteEndpoint;
        public Task SendAsync(ReadOnlyMemory<byte> data, CancellationToken ct = default) => inner.SendAsync(data, ct);
        public Task<Payload> ReceiveAsync(CancellationToken ct = default) => inner.ReceiveAsync(ct);
        public ValueTask DisposeAsync() => inner.DisposeAsync();
    }

    private sealed class RootService : ISubServiceLifecycleRoot
    {
        public Task<ISubServiceLifecycleChild> CreateAsync(CancellationToken ct = default)
            => Task.FromResult<ISubServiceLifecycleChild>(new ChildService());
    }

    private sealed class ChildService : ISubServiceLifecycleChild
    {
        public Task<int> PingAsync(CancellationToken ct = default) => Task.FromResult(42);

        public ValueTask DisposeAsync() => default;
    }
}
