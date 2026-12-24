using System.Buffers;
using DotBoxD.Capabilities;
using DotBoxD.Codecs.MessagePack;
using DotBoxD.Services.Peer;
using DotBoxD.Services.Protocol;
using DotBoxD.Services.Serialization;
using DotBoxD.Services.Server;
using DotBoxD.Services.Transport;
using Xunit;

namespace DotBoxD.Services.Tests.Capabilities;

/// <summary>A remote that stops reading parks a response write, which must not keep the peer from stopping.</summary>
public sealed class PolicyBoundPeerStopTests
{
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(10);

    [Theory]
    [InlineData("Run")]
    [InlineData("Fail")]
    public async Task Remote_close_ends_a_stalled_write(string method)
    {
        var stream = new StalledWriteStream(method);
        var peer = CreatePeer(stream);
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
        var stream = new StalledWriteStream("Run");
        var peer = CreatePeer(stream).Start();
        await stream.WriteStalled.Task.WaitAsync(TestTimeout);

        await peer.DisposeAsync().AsTask().WaitAsync(TestTimeout);
    }

    private static RpcPeer CreatePeer(Stream stream)
    {
        var identity = new PluginIdentity("stalled", "1");
        return RpcPeer.Over(new StreamConnection(stream, ownsStream: false), new MessagePackRpcSerializer(), new RpcPeerOptions
        {
            InboundCapabilitySession = new CapabilitySession(identity, 1),
            InboundCapabilityPolicy = new CapabilityPolicy(identity, 1, [new("work.run")], [new("work.run", "Work", ["Run", "Fail"])]),
            InboundCapabilityResolver = static (_, _, _) => "work.run"
        }).Provide(new WorkDispatcher());
    }

    private sealed class StalledWriteStream : Stream
    {
        private ReadOnlyMemory<byte> _request;

        public StalledWriteStream(string method)
        {
            using var frame = MessageFramer.FrameMessage(
                new MessagePackRpcSerializer(),
                1,
                MessageType.Request,
                new RpcRequest { MessageId = 1, ServiceName = "Work", MethodName = method },
                ReadOnlySpan<byte>.Empty);
            _request = frame.Memory.ToArray();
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
            if (_request.IsEmpty)
            {
                await RemoteClosed.Task.WaitAsync(cancellationToken);
                return 0;
            }

            var count = Math.Min(buffer.Length, _request.Length);
            _request[..count].CopyTo(buffer);
            _request = _request[count..];
            return count;
        }

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            WriteStalled.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        }

        public override void Flush() => throw new NotSupportedException();

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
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
    }
}
