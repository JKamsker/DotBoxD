using System.Collections.Concurrent;
using DotBoxD.Capabilities;
using DotBoxD.Codecs.MessagePack;
using DotBoxD.Services.Peer;
using DotBoxD.Services.Tests.Support;
using DotBoxD.Services.Protocol;
using DotBoxD.Services.Server;
using DotBoxD.Services.Streaming.Remote;
using Xunit;

namespace DotBoxD.Services.Tests.Server;

public sealed class RpcCapabilityPolicyTests
{
    [Fact]
    public async Task CallbackGrantPermitsOnlyTheApprovedServiceAndMethodForTheCurrentLease()
    {
        using var store = new CapabilityPolicyStore();
        var identity = new PluginIdentity("callback", "1");
        var policy = store.Publish(identity, [new("rpc.callback")], [new("rpc.callback", "Events", ["Notify"])]);
        using var lease = store.OpenSession(identity);
        var (left, right) = InMemoryPipe.CreateConnectionPair();
        await using var server = RpcPeer.Over(left, new MessagePackRpcSerializer(),
            new RpcPeerOptions { InboundCapabilityPolicy = policy, InboundCapabilitySession = lease.Session }).Start();
        var events = new CountingDispatcher("Events");
        var other = new CountingDispatcher("Other");
        await using var client = RpcPeer.Over(right, new MessagePackRpcSerializer())
            .Provide(events).Provide(other).Start();

        await server.InvokeAsync("Events", "Notify");
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => server.InvokeAsync("Events", "Other"));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => server.InvokeAsync("Other", "Notify"));
        store.Publish(identity, [], []);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => server.InvokeAsync("Events", "Notify"));
        Assert.Equal(1, events.Calls);
        Assert.Equal(0, other.Calls);
    }

    [Fact]
    public async Task RevokeDisconnectsPeerAndInvalidatesItsRemoteHandles()
    {
        var store = new CapabilityPolicyStore();
        var identity = new PluginIdentity("peer", "1");
        var policy = store.Publish(identity, [], []);
        using var lease = store.OpenSession(identity);
        var (left, right) = InMemoryPipe.CreateConnectionPair();
        await using var server = RpcPeer.Over(left, new MessagePackRpcSerializer(),
            new RpcPeerOptions { InboundCapabilityPolicy = policy, InboundCapabilitySession = lease.Session }).Start();
        await using var client = RpcPeer.Over(right, new MessagePackRpcSerializer()).Start();
        var disconnected = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        client.Disconnected += (_, _) => disconnected.TrySetResult(true);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => server.InvokeAsync<int>("Callback", "Read"));
        Assert.True(store.Revoke(identity.Id));
        await disconnected.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(server.IsConnected);
        Assert.False(client.IsConnected);
    }

    [Fact]
    public void MissingPolicyAndPermissiveAdditionalChecksCannotBypassGrants()
    {
        var identity = new PluginIdentity("peer", "1");
        var session = new CapabilitySession(identity, 1);
        var policy = new CapabilityPolicy(identity, 1, [new("rpc.invoke")], []);
        var dispatcher = new CapabilityCountingDispatcher("Protected", "rpc.invoke");
        var request = new RpcRequest { MessageId = 1, ServiceName = dispatcher.ServiceName, MethodName = "Run" };
        Assert.False(new RpcCapabilityAuthorization(session, null, null, null).IsAllowed(request, dispatcher));
        Assert.False(new RpcCapabilityAuthorization(session, policy, null,
            (s, _, _, _) => new CapabilityDecision(true, "ok", s.Identity, s.PolicyVersion)).IsAllowed(request, dispatcher));
    }

    [Fact]
    public async Task BuildAsync_UsesGeneratedDispatcherCapabilityMetadata()
    {
        var serializer = new MessagePackRpcSerializer();
        var dispatcher = new CapabilityCountingDispatcher("Protected", "rpc.invoke");
        var identity = new PluginIdentity("plugin", "1.0.0");
        var policy = new CapabilityPolicy(
            identity,
            1,
            new[] { new CapabilityRequest("rpc.invoke") },
            new[] { new CapabilityGrant("rpc.invoke", "Protected", new[] { "Run" }) });
        var builder = new RpcDispatchResponseBuilder(
            serializer,
            new ConcurrentDictionary<string, IServiceDispatcher>(
                new[] { new KeyValuePair<string, IServiceDispatcher>(dispatcher.ServiceName, dispatcher) }),
            capabilitySession: new CapabilitySession(identity, 1),
            capabilityPolicy: policy);

        using var result = await builder.BuildAsync(
            new RpcRequest { MessageId = 11, ServiceName = dispatcher.ServiceName, MethodName = "Run" },
            11,
            ReadOnlyMemory<byte>.Empty,
            new InstanceRegistry(),
            RpcStreamingContext.Disabled,
            dispatcher,
            CancellationToken.None);

        Assert.Equal(1, dispatcher.Calls);
        Assert.True(MessageFramer.TryReadFrame(result.FrameMemory, out _, out var messageType, out _, out _));
        Assert.Equal(MessageType.Response, messageType);
    }

    [Fact]
    public async Task BuildAsync_UsesTheSharedPolicyResolverForResourceAuthorization()
    {
        var serializer = new MessagePackRpcSerializer();
        var dispatcher = new CountingDispatcher("Protected");
        var identity = new PluginIdentity("plugin", "1.0.0");
        var policy = new CapabilityPolicy(
            identity,
            1,
            new[] { new CapabilityRequest("rpc.invoke") },
            new[] { new CapabilityGrant("rpc.invoke", "Protected", new[] { "Run" }) });
        var builder = new RpcDispatchResponseBuilder(
            serializer,
            new ConcurrentDictionary<string, IServiceDispatcher>(
                new[] { new KeyValuePair<string, IServiceDispatcher>(dispatcher.ServiceName, dispatcher) }),
            capabilitySession: new CapabilitySession(identity, 1),
            capabilityPolicy: policy,
            capabilityResolver: static (_, _, _) => "rpc.invoke");

        using var result = await builder.BuildAsync(
            new RpcRequest { MessageId = 10, ServiceName = dispatcher.ServiceName, MethodName = "Run" },
            10,
            ReadOnlyMemory<byte>.Empty,
            new InstanceRegistry(),
            RpcStreamingContext.Disabled,
            dispatcher,
            CancellationToken.None);

        Assert.Equal(1, dispatcher.Calls);
        Assert.True(MessageFramer.TryReadFrame(result.FrameMemory, out _, out var messageType, out _, out _));
        Assert.Equal(MessageType.Response, messageType);
    }
}
