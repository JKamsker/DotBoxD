using System.Buffers;
using System.Runtime.CompilerServices;
using DotBoxD.Capabilities;
using DotBoxD.Codecs.MessagePack;
using DotBoxD.Services.Exceptions;
using DotBoxD.Services.Peer;
using DotBoxD.Services.Protocol;
using DotBoxD.Services.Serialization;
using DotBoxD.Services.Server;
using DotBoxD.Services.Streaming.Remote;
using DotBoxD.Services.Testing;
using DotBoxD.Services.Transport;
using Xunit;

namespace DotBoxD.Services.Tests.Peer.Hardening;

/// <summary>A remote that stops reading parks a frame write, which must not keep the peer from stopping.</summary>
public sealed class StalledWritePeerStopTests
{
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(10);

    [Theory]
    [InlineData("Run", MessageType.Response, true, false)]
    [InlineData("Run", MessageType.Response, true, true)]
    [InlineData("Fail", MessageType.Error, true, false)]
    [InlineData("Fail", MessageType.Error, true, true)]
    [InlineData("Upload", MessageType.StreamCancel, true, false)]
    [InlineData("Upload", MessageType.StreamCancel, true, true)]
    [InlineData("Upload", MessageType.StreamCancel, false, false)]
    [InlineData("Upload", MessageType.StreamCancel, false, true)]
    [InlineData("Stream", MessageType.Error, true, false)]
    [InlineData("Stream", MessageType.Error, true, true)]
    [InlineData("Stream", MessageType.Error, false, false)]
    [InlineData("Stream", MessageType.Error, false, true)]
    public async Task Remote_close_ends_a_stalled_write(string method, MessageType stalled, bool policyBound, bool wrapped)
    {
        using var stream = new StalledWriteStream(method, stalled);
        var peer = CreatePeer(stream, policyBound, wrapped);
        var disconnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        peer.Disconnected += (_, _) => disconnected.TrySetResult();
        peer.Start();
        await stream.WriteStalled.Task.WaitAsync(TestTimeout);

        stream.RemoteClosed.SetResult();

        await disconnected.Task.WaitAsync(TestTimeout);
        await peer.DisposeAsync().AsTask().WaitAsync(TestTimeout);
    }

    [Fact]
    public async Task Dispose_ends_a_stalled_write_on_a_stream_the_connection_does_not_own()
    {
        using var stream = new StalledWriteStream("Run", MessageType.Response);
        var peer = CreatePeer(stream, policyBound: true).Start();
        await stream.WriteStalled.Task.WaitAsync(TestTimeout);

        await peer.DisposeAsync().AsTask().WaitAsync(TestTimeout);
    }

    [Fact]
    public async Task Dispose_ends_a_stalled_cancel_of_an_outbound_call()
    {
        using var stream = new StalledWriteStream("Run", MessageType.Cancel);
        var peer = CreatePeer(stream, policyBound: false).Start();
        using var cancellation = new CancellationTokenSource();
        var call = peer.InvokeAsync("Remote", "Run", cancellation.Token);
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call.WaitAsync(TestTimeout));
        await stream.WriteStalled.Task.WaitAsync(TestTimeout);

        await peer.DisposeAsync().AsTask().WaitAsync(TestTimeout);
    }

    [Fact]
    public async Task Dispose_fails_an_outbound_call_whose_request_write_stays_stalled()
    {
        using var stream = new StalledWriteStream("Run", MessageType.Request);
        var peer = CreatePeer(stream, policyBound: false).Start();
        var call = peer.InvokeAsync("Remote", "Run");
        await stream.WriteStalled.Task.WaitAsync(TestTimeout);

        await peer.DisposeAsync().AsTask().WaitAsync(TestTimeout);

        await Assert.ThrowsAsync<ServiceConnectionException>(() => call.WaitAsync(TestTimeout));
    }

    private static RpcPeer CreatePeer(Stream stream, bool policyBound, bool wrapped = false)
    {
        var identity = new PluginIdentity("stalled", "1");
        var options = policyBound
            ? new RpcPeerOptions
            {
                MaxResponseStreamsPerPeer = 1,
                InboundCapabilitySession = new CapabilitySession(identity, 1),
                InboundCapabilityPolicy = new CapabilityPolicy(identity, 1, [new("work.run")],
                    [new("work.run", "Work", ["Run", "Fail", "Upload", "Stream"])]),
                InboundCapabilityResolver = static (_, _, _) => "work.run"
            }
            : new RpcPeerOptions { MaxResponseStreamsPerPeer = 1 };
        IRpcChannel channel = new StreamConnection(stream, ownsStream: false);
        if (wrapped)
        {
            channel = new FaultInjectingRpcChannel(channel, static (_, _, _) => default);
        }

        return RpcPeer.Over(channel, new MessagePackRpcSerializer(), options)
            .Provide(new WorkDispatcher());
    }

    /// <summary>Delivers two calls of a method, so the second response stream exceeds the limit of one.</summary>
    private sealed class StalledWriteStream : Stream
    {
        private readonly TaskCompletionSource _disposed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly MessageType _stalled;
        private ReadOnlyMemory<byte> _requests;

        public StalledWriteStream(string method, MessageType stalled)
        {
            _stalled = stalled;
            _requests = (byte[])[.. FrameRequest(1, method), .. FrameRequest(2, method)];
        }

        public TaskCompletionSource WriteStalled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource RemoteClosed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (_requests.IsEmpty)
            {
                await RemoteClosed.Task.WaitAsync(cancellationToken);
                return 0;
            }

            var count = Math.Min(buffer.Length, _requests.Length);
            _requests[..count].CopyTo(buffer);
            _requests = _requests[count..];
            return count;
        }

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            Assert.True(MessageFramer.TryReadFrameHeader(buffer, out _, out var type));
            if (type != _stalled)
            {
                return;
            }

            WriteStalled.TrySetResult();
            await _disposed.Task.WaitAsync(cancellationToken);
            throw new ObjectDisposedException(nameof(StalledWriteStream));
        }

        /// <summary>Ends a write that outlives its peer; it would keep a shared pooled send operation.</summary>
        protected override void Dispose(bool disposing)
        {
            _disposed.TrySetResult();
            base.Dispose(disposing);
        }

        public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public override void Flush() => throw new NotSupportedException();

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        private static byte[] FrameRequest(int messageId, string method)
        {
            using var frame = MessageFramer.FrameMessage(
                new MessagePackRpcSerializer(),
                messageId,
                MessageType.Request,
                new RpcRequest
                {
                    MessageId = messageId,
                    ServiceName = "Work",
                    MethodName = method,
                    Streams = method == "Upload" ? [new RpcStreamHandle(messageId, RpcStreamKind.Items)] : null
                },
                ReadOnlySpan<byte>.Empty);
            return frame.Memory.ToArray();
        }
    }

    private sealed class WorkDispatcher : IServiceDispatcher
    {
        public string ServiceName => "Work";

        public Task DispatchAsync(
            string method,
            ReadOnlyMemory<byte> payload,
            ISerializer serializer,
            IInstanceRegistry registry,
            IBufferWriter<byte> output,
            CancellationToken ct = default) =>
            method == "Fail" ? Task.FromException(new InvalidOperationException("failed")) : Task.CompletedTask;

        public Task DispatchAsync(
            string method,
            ReadOnlyMemory<byte> payload,
            ISerializer serializer,
            IInstanceRegistry registry,
            IBufferWriter<byte> output,
            IRpcStreamingContext streaming,
            CancellationToken ct = default)
        {
            if (method == "Stream")
            {
                streaming.SetResponse(IdleAsync());
            }

            return DispatchAsync(method, payload, serializer, registry, output, ct);
        }

        private static async IAsyncEnumerable<int> IdleAsync([EnumeratorCancellation] CancellationToken ct = default)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, ct);
            yield return 0;
        }
    }
}
