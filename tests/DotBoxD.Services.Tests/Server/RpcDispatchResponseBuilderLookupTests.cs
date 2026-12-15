using System.Buffers;
using System.Collections.Concurrent;
using DotBoxD.Capabilities;
using DotBoxD.Codecs.MessagePack;
using DotBoxD.Services.Diagnostics;
using DotBoxD.Services.Protocol;
using DotBoxD.Services.Serialization;
using DotBoxD.Services.Server;
using DotBoxD.Services.Streaming.Remote;
using Xunit;

namespace DotBoxD.Services.Tests.Server;

public sealed class RpcDispatchResponseBuilderLookupTests
{
    [Fact]
    public async Task BuildAsync_DeniedCapabilityDoesNotInvokeDispatcher()
    {
        var serializer = new MessagePackRpcSerializer();
        var dispatcher = new CountingDispatcher("Protected");
        var identity = new PluginIdentity("plugin", "1.0.0");
        var session = new CapabilitySession(identity, 1);
        var builder = new RpcDispatchResponseBuilder(
            serializer,
            new ConcurrentDictionary<string, IServiceDispatcher>(
                new[] { new KeyValuePair<string, IServiceDispatcher>(dispatcher.ServiceName, dispatcher) }),
            capabilitySession: session,
            capabilityAuthorizer: static (_, _, _, _) =>
                new CapabilityDecision(false, "denied", new PluginIdentity("plugin", "1.0.0"), 1));

        using var result = await builder.BuildAsync(
            new RpcRequest { MessageId = 9, ServiceName = dispatcher.ServiceName, MethodName = "Run" },
            9,
            ReadOnlyMemory<byte>.Empty,
            new InstanceRegistry(),
            RpcStreamingContext.Disabled,
            dispatcher,
            CancellationToken.None);

        Assert.Equal(0, dispatcher.Calls);
        Assert.True(MessageFramer.TryReadFrame(result.FrameMemory, out _, out var messageType, out var envelope, out _));
        Assert.Equal(MessageType.Error, messageType);
        var response = serializer.Deserialize<RpcResponse>(envelope);
        Assert.Equal(RpcErrorTypes.CapabilityDenied, response.ErrorType);
    }

    [Fact]
    public void FreezeDispatchers_KeepsSnapshotForLaterResolution()
    {
        var dispatcher = new NoopDispatcher("FrozenTarget");
        var dispatchers = new ConcurrentDictionary<string, IServiceDispatcher>();
        Assert.True(dispatchers.TryAdd(dispatcher.ServiceName, dispatcher));
        var builder = new RpcDispatchResponseBuilder(new MessagePackRpcSerializer(), dispatchers);
        var request = new RpcRequest
        {
            MessageId = 1,
            ServiceName = dispatcher.ServiceName,
            MethodName = "Noop",
        };

        builder.FreezeDispatchers();
        builder.FreezeDispatchers();
        Assert.True(dispatchers.TryRemove(dispatcher.ServiceName, out _));

        Assert.True(builder.TryResolveDispatcher(request, out var resolved));
        Assert.Same(dispatcher, resolved);
    }

    [Fact]
    public async Task BuildAsync_WithResolvedDispatcher_DoesNotLookupDispatcherAgain()
    {
        var dispatcher = new NoopDispatcher("LookupTarget");
        var dispatchers = new CountingDispatcherMap(dispatcher);
        var builder = new RpcDispatchResponseBuilder(new MessagePackRpcSerializer(), dispatchers);
        var request = new RpcRequest
        {
            MessageId = 1,
            ServiceName = dispatcher.ServiceName,
            MethodName = "Noop",
        };

        Assert.True(builder.TryResolveDispatcher(request, out var resolved));
        Assert.Same(dispatcher, resolved);
        Assert.Equal(1, dispatchers.TryGetValueCount);

        using var result = await builder.BuildAsync(
            request,
            messageId: 1,
            ReadOnlyMemory<byte>.Empty,
            new InstanceRegistry(),
            RpcStreamingContext.Disabled,
            resolved,
            CancellationToken.None);

        Assert.Equal(1, dispatchers.TryGetValueCount);
        Assert.True(MessageFramer.TryReadFrame(
            result.FrameMemory,
            out _,
            out var messageType,
            out _,
            out _));
        Assert.Equal(MessageType.Response, messageType);
    }

    [Fact]
    public async Task BuildAsync_WithMissingDispatcher_ReturnsServiceNotFoundError()
    {
        var serializer = new MessagePackRpcSerializer();
        var builder = new RpcDispatchResponseBuilder(
            serializer,
            new ConcurrentDictionary<string, IServiceDispatcher>());

        using var result = await builder.BuildAsync(
            new RpcRequest
            {
                MessageId = 2,
                ServiceName = "Missing",
                MethodName = "Noop",
            },
            messageId: 2,
            ReadOnlyMemory<byte>.Empty,
            new InstanceRegistry(),
            RpcStreamingContext.Disabled,
            CancellationToken.None);

        Assert.True(MessageFramer.TryReadFrame(
            result.FrameMemory,
            out _,
            out var messageType,
            out var envelope,
            out _));
        Assert.Equal(MessageType.Error, messageType);
        var response = serializer.Deserialize<RpcResponse>(envelope);
        Assert.False(response.IsSuccess);
        Assert.Equal(RpcErrorTypes.ServiceNotFound, response.ErrorType);
    }

    [Fact]
    public async Task BuildAsync_WithStreamingInstance_UsesInstanceStreamingDispatcher()
    {
        var serializer = new MessagePackRpcSerializer();
        var dispatcher = new StreamingInstanceDispatcher();
        var builder = new RpcDispatchResponseBuilder(
            serializer,
            new ConcurrentDictionary<string, IServiceDispatcher>());

        using var result = await builder.BuildAsync(
            new RpcRequest
            {
                MessageId = 3,
                ServiceName = dispatcher.ServiceName,
                MethodName = "Noop",
                InstanceId = "child-1",
            },
            messageId: 3,
            ReadOnlyMemory<byte>.Empty,
            new InstanceRegistry(),
            RpcStreamingContext.Disabled,
            dispatcher,
            CancellationToken.None);

        Assert.Equal("child-1", dispatcher.InstanceId);
        Assert.True(MessageFramer.TryReadFrame(
            result.FrameMemory,
            out _,
            out var messageType,
            out var envelope,
            out _));
        Assert.Equal(MessageType.Response, messageType);
        var response = serializer.Deserialize<RpcResponse>(envelope);
        Assert.True(response.IsSuccess);
    }

    private sealed class NoopDispatcher(string serviceName) : IServiceDispatcher, INonStreamingServiceDispatcher
    {
        public string ServiceName { get; } = serviceName;

        public Task DispatchAsync(
            string method,
            ReadOnlyMemory<byte> payload,
            ISerializer serializer,
            IInstanceRegistry registry,
            IBufferWriter<byte> output,
            CancellationToken ct = default) =>
            Task.CompletedTask;
    }

    private sealed class StreamingInstanceDispatcher : IServiceDispatcher
    {
        public string ServiceName => "StreamingInstance";

        public string? InstanceId { get; private set; }

        public Task DispatchAsync(
            string method,
            ReadOnlyMemory<byte> payload,
            ISerializer serializer,
            IInstanceRegistry registry,
            IBufferWriter<byte> output,
            CancellationToken ct = default) =>
            throw new InvalidOperationException("Expected streaming instance dispatch.");

        public Task DispatchOnInstanceAsync(
            string instanceId,
            string method,
            ReadOnlyMemory<byte> payload,
            ISerializer serializer,
            IInstanceRegistry registry,
            IBufferWriter<byte> output,
            IRpcStreamingContext streaming,
            CancellationToken ct = default)
        {
            InstanceId = instanceId;
            serializer.Serialize(output, 123);
            return Task.CompletedTask;
        }
    }

    private sealed class CountingDispatcherMap : IReadOnlyDictionary<string, IServiceDispatcher>
    {
        private readonly IServiceDispatcher _dispatcher;

        public CountingDispatcherMap(IServiceDispatcher dispatcher) => _dispatcher = dispatcher;

        public int TryGetValueCount { get; private set; }

        public IEnumerable<string> Keys
        {
            get
            {
                yield return _dispatcher.ServiceName;
            }
        }

        public IEnumerable<IServiceDispatcher> Values
        {
            get
            {
                yield return _dispatcher;
            }
        }

        public int Count => 1;

        public IServiceDispatcher this[string key] =>
            key == _dispatcher.ServiceName ? _dispatcher : throw new KeyNotFoundException(key);

        public bool ContainsKey(string key) => key == _dispatcher.ServiceName;

        public bool TryGetValue(string key, out IServiceDispatcher value)
        {
            TryGetValueCount++;
            if (key == _dispatcher.ServiceName)
            {
                value = _dispatcher;
                return true;
            }

            value = null!;
            return false;
        }

        public IEnumerator<KeyValuePair<string, IServiceDispatcher>> GetEnumerator()
        {
            yield return new KeyValuePair<string, IServiceDispatcher>(
                _dispatcher.ServiceName,
                _dispatcher);
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() =>
            GetEnumerator();
    }
}
