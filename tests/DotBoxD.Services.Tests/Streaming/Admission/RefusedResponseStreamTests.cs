using System.Buffers;
using DotBoxD.Codecs.MessagePack;
using DotBoxD.Services.Exceptions;
using DotBoxD.Services.Peer;
using DotBoxD.Services.Serialization;
using DotBoxD.Services.Server;
using DotBoxD.Services.Streaming.Remote;
using DotBoxD.Services.Tests.Support;
using Xunit;

namespace DotBoxD.Services.Tests.Streaming.Admission;

/// <summary>
/// A caller at its own inbound stream limit fails the call, but the remote only answered it: the refusal is no violation,
/// and the remote's stream ends instead of waiting for credit until the connection closes.
/// </summary>
public sealed class RefusedResponseStreamTests
{
    private const int Limit = 2;
    private const int Refused = 6;
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task Streams_past_the_callers_limit_end_on_the_remote_and_are_not_violations()
    {
        var (clientPipe, serverPipe) = InMemoryPipe.CreateConnectionPair();
        var dispatcher = new StreamingDispatcher();
        await using var server = RpcPeer.Over(serverPipe, new MessagePackRpcSerializer()).Provide(dispatcher).Start();
        await using var client = RpcPeer.Over(clientPipe, new MessagePackRpcSerializer(), new RpcPeerOptions
        {
            MaxInboundStreamsPerPeer = Limit,
            MaxProtocolErrorsPerSecond = 1
        }).Start();
        var accepted = new List<Stream>();
        for (var i = 0; i < Limit; i++)
        {
            accepted.Add(await client.InvokeStreamAsync("Svc", "Run").WaitAsync(TestTimeout));
        }

        for (var i = 0; i < Refused; i++)
        {
            var error = await Assert.ThrowsAsync<ServiceProtocolException>(
                () => client.InvokeStreamAsync("Svc", "Run").WaitAsync(TestTimeout));
            Assert.Contains("capacity exceeded", error.Message, StringComparison.Ordinal);
        }

        await dispatcher.RefusedEnded.WaitAsync(TestTimeout);
        Assert.True(client.IsConnected);

        foreach (var stream in accepted)
        {
            await stream.DisposeAsync();
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_stream_answering_a_non_streaming_call_ends_on_the_remote(bool valueTask)
    {
        var (clientPipe, serverPipe) = InMemoryPipe.CreateConnectionPair();
        var dispatcher = new StreamingDispatcher();
        await using var server = RpcPeer.Over(serverPipe, new MessagePackRpcSerializer()).Provide(dispatcher).Start();
        await using var client = RpcPeer.Over(clientPipe, new MessagePackRpcSerializer()).Start();

        for (var i = 0; i < Refused; i++)
        {
            var call = valueTask
                ? client.InvokeValueAsync<int, int>("Svc", "Run", 1).AsTask()
                : client.InvokeAsync<int, int>("Svc", "Run", 1);
            await Assert.ThrowsAsync<ServiceProtocolException>(() => call.WaitAsync(TestTimeout));
        }

        await dispatcher.RefusedEnded.WaitAsync(TestTimeout);
    }

    private sealed class StreamingDispatcher : IServiceDispatcher
    {
        private readonly TaskCompletionSource _refusedEnded = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _ended;

        public string ServiceName => "Svc";

        public Task RefusedEnded => _refusedEnded.Task;

        public Task DispatchAsync(
            string method,
            ReadOnlyMemory<byte> payload,
            ISerializer serializer,
            IInstanceRegistry registry,
            IBufferWriter<byte> output,
            CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task DispatchAsync(
            string method,
            ReadOnlyMemory<byte> payload,
            ISerializer serializer,
            IInstanceRegistry registry,
            IBufferWriter<byte> output,
            IRpcStreamingContext streaming,
            CancellationToken ct = default)
        {
            streaming.SetResponse(new LargeStream(OnEnded));
            return Task.CompletedTask;
        }

        private void OnEnded()
        {
            if (Interlocked.Increment(ref _ended) == Refused)
            {
                _refusedEnded.TrySetResult();
            }
        }
    }

    /// <summary>More data than the credit window covers, so only a cancel ends it while nobody reads.</summary>
    private sealed class LargeStream(Action ended) : MemoryStream(new byte[4 * 1024 * 1024])
    {
        private int _disposed;

        protected override void Dispose(bool disposing)
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                ended();
            }

            base.Dispose(disposing);
        }
    }
}
