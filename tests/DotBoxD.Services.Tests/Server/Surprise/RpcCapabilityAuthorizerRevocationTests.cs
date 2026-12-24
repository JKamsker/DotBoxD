using DotBoxD.Capabilities;
using DotBoxD.Codecs.MessagePack;
using DotBoxD.Services.Peer;
using DotBoxD.Services.Server;
using DotBoxD.Services.Serialization;
using DotBoxD.Services.Tests.Support;
using Xunit;

namespace DotBoxD.Services.Tests.Server.Surprise;

public sealed class RpcCapabilityAuthorizerRevocationTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task CallbackRevocationIsRecheckedBeforeDispatchAndAudit()
    {
        var identity = new PluginIdentity("callback-revocation", "1");
        var policy = new CapabilityPolicy(identity, 1, [], []);
        using var lease = new CapabilitySessionLease(policy);
        var audit = new RecordingAuditSink();
        var dispatcher = new RevocationCountingDispatcher();
        var options = new RpcPeerOptions
        {
            InboundCapabilitySession = lease.Session,
            InboundCapabilityAuthorizer = (session, _, _, _) =>
            {
                lease.Dispose();
                return new CapabilityDecision(true, "granted", session.Identity, session.PolicyVersion);
            },
            CapabilityAudit = audit
        };
        var (left, right) = InMemoryPipe.CreateConnectionPair();
        await using var server = RpcPeer.Over(left, new MessagePackRpcSerializer(), options)
            .Provide(dispatcher)
            .Start();
        await using var client = RpcPeer.Over(right, new MessagePackRpcSerializer()).Start();

        try
        {
            await client.InvokeAsync(dispatcher.ServiceName, "Run").WaitAsync(Timeout);
        }
        catch (Exception ex)
        {
            // Session revocation may close the peer before it can return a capability-denied frame.
            Assert.NotNull(ex);
        }

        await audit.Recorded.WaitAsync(Timeout);
        Assert.Equal(0, dispatcher.Calls);
        var entry = Assert.Single(audit.Snapshot());
        Assert.Equal("rpc.dispatch", entry.Operation);
        Assert.False(entry.Allowed);
    }

    private sealed class RecordingAuditSink : ICapabilityAuditSink
    {
        private readonly CapabilityAuditBuffer _buffer = new();
        private readonly TaskCompletionSource<bool> _recorded =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Recorded => _recorded.Task;

        public void Record(CapabilityAuditEvent auditEvent)
        {
            _buffer.Record(auditEvent);
            _recorded.TrySetResult(true);
        }

        public IReadOnlyList<CapabilityAuditEvent> Snapshot() => _buffer.Snapshot();
    }

    private sealed class RevocationCountingDispatcher : IServiceDispatcher, INonStreamingServiceDispatcher
    {
        public string ServiceName => "Protected";

        public int Calls { get; private set; }

        public Task DispatchAsync(
            string method,
            ReadOnlyMemory<byte> payload,
            ISerializer serializer,
            IInstanceRegistry registry,
            System.Buffers.IBufferWriter<byte> output,
            CancellationToken ct = default)
        {
            Calls++;
            return Task.CompletedTask;
        }
    }
}
