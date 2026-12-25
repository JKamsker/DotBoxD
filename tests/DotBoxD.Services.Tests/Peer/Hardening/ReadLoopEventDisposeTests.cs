using DotBoxD.Codecs.MessagePack;
using DotBoxD.Services.Peer;
using DotBoxD.Services.Protocol;
using DotBoxD.Services.Transport;
using Xunit;

namespace DotBoxD.Services.Tests.Peer.Hardening;

/// <summary>An event handler that blocks on disposing its peer must not wait for the read loop that is running it.</summary>
public sealed class ReadLoopEventDisposeTests
{
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task ReadError_handler_can_block_on_dispose()
    {
        var invalidFrame = new MemoryStream();
        invalidFrame.Write(Enumerable.Repeat((byte)0xFF, 32).ToArray());
        invalidFrame.Position = 0;
        var peer = RpcPeer.Over(new StreamConnection(invalidFrame), new MessagePackRpcSerializer());
        var disposed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        peer.ReadError += (_, _) => BlockOnDispose(peer, disposed);
        peer.Start();

        await disposed.Task.WaitAsync(TestTimeout);
        await peer.DisposeAsync().AsTask().WaitAsync(TestTimeout);
    }

    [Fact]
    public async Task ProtocolError_handler_can_block_on_dispose()
    {
        var connection = new StalledWriteConnection();
        var peer = RpcPeer.Over(connection, new MessagePackRpcSerializer());
        var disposed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        peer.ProtocolError += (_, _) => BlockOnDispose(peer, disposed);
        peer.Start();
        var mismatchedId = MessageFramer.FrameMessage(
            new MessagePackRpcSerializer(),
            1,
            MessageType.Request,
            new RpcRequest { MessageId = 2, ServiceName = "Service", MethodName = "Run" },
            ReadOnlySpan<byte>.Empty);

        connection.Enqueue(mismatchedId);

        await disposed.Task.WaitAsync(TestTimeout);
        await peer.DisposeAsync().AsTask().WaitAsync(TestTimeout);
    }

    private static void BlockOnDispose(RpcPeer peer, TaskCompletionSource disposed)
    {
        peer.DisposeAsync().AsTask().GetAwaiter().GetResult();
        disposed.SetResult();
    }
}
