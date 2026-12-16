using System.Collections.Concurrent;
using DotBoxD.Capabilities;
using DotBoxD.Codecs.MessagePack;
using DotBoxD.Services.Protocol;
using DotBoxD.Services.Server;
using DotBoxD.Services.Streaming.Remote;
using Xunit;

namespace DotBoxD.Services.Tests.Server;

public sealed class RpcCapabilityAuditFailureTests
{
    [Fact]
    public async Task ThrowingCapabilityAuditSinkDoesNotBlockAuthorizedDispatch()
    {
        var serializer = new MessagePackRpcSerializer();
        var dispatcher = new CapabilityCountingDispatcher("Protected", "rpc.invoke");
        var identity = new PluginIdentity("plugin", "1.0.0");
        var policy = new CapabilityPolicy(
            identity,
            1,
            new[] { new CapabilityRequest("rpc.invoke") },
            new[] { new CapabilityGrant("rpc.invoke", "Protected", new[] { "Run" }) });
        var audit = new ThrowingCapabilityAuditSink();
        var builder = new RpcDispatchResponseBuilder(
            serializer,
            new ConcurrentDictionary<string, IServiceDispatcher>(
                new[] { new KeyValuePair<string, IServiceDispatcher>(dispatcher.ServiceName, dispatcher) }),
            capabilitySession: new CapabilitySession(identity, 1),
            capabilityPolicy: policy,
            capabilityAudit: audit);

        using var result = await builder.BuildAsync(
            new RpcRequest { MessageId = 12, ServiceName = dispatcher.ServiceName, MethodName = "Run" },
            12,
            ReadOnlyMemory<byte>.Empty,
            new InstanceRegistry(),
            RpcStreamingContext.Disabled,
            dispatcher,
            CancellationToken.None);

        Assert.Equal(1, dispatcher.Calls);
        Assert.Equal(1, audit.Calls);
        Assert.True(MessageFramer.TryReadFrame(result.FrameMemory, out _, out var messageType, out _, out _));
        Assert.Equal(MessageType.Response, messageType);
    }

    private sealed class ThrowingCapabilityAuditSink : ICapabilityAuditSink
    {
        private int _calls;

        public int Calls => _calls;

        public void Record(CapabilityAuditEvent auditEvent)
        {
            _ = Interlocked.Increment(ref _calls);
            throw new InvalidOperationException("audit sink sentinel");
        }
    }
}
