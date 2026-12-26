using System.Buffers;
using System.IO.Pipes;
using DotBoxD.Codecs.MessagePack;
using DotBoxD.Services.Peer;
using DotBoxD.Services.Protocol;
using DotBoxD.Services.Serialization;
using DotBoxD.Services.Server;
using DotBoxD.Services.Streaming.Frames;
using DotBoxD.Services.Tests.Transport.Send.TcpPooling;
using DotBoxD.Services.Transport;
using DotBoxD.Transports.Tcp;
using Xunit;

namespace DotBoxD.Services.Tests.Peer.Hardening;

/// <summary>
/// Cancelling a call while its request is being written used to cut the frame off and close the connection, which
/// failed every other call on it. Only the cancelled call may end.
/// </summary>
[Collection(TcpFrameSendOperationCollection.Name)]
public sealed class CancelledCallSharedConnectionTests
{
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(10);
    private static readonly byte[] LargeRequest = new byte[12 * 1024 * 1024];

    public static TheoryData<string, bool, bool> Shapes()
    {
        var data = new TheoryData<string, bool, bool>();
        foreach (var shape in new[] { "task-response", "task-no-response", "pooled-response", "pooled-no-response", "upload" })
        {
            data.Add(shape, false, false);
            data.Add(shape, true, false);
            data.Add(shape, true, true);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Shapes))]
    public async Task Cancelling_a_call_during_its_request_write_keeps_other_calls_working(
        string shape,
        bool finiteTimeout,
        bool namedPipe)
    {
        var (local, remoteChannel) = namedPipe ? await ConnectPipeAsync() : await ConnectTcpAsync();
        await using var remoteOwner = remoteChannel;
        var options = new RpcPeerOptions
        {
            RequestTimeout = finiteTimeout ? TimeSpan.FromSeconds(30) : Timeout.InfiniteTimeSpan,
            EnableLowAllocationValueTaskInvocations = true,
        };
        await using var client = RpcPeer.Over(local, new MessagePackRpcSerializer(), options).Start();
        using var cancellation = new CancellationTokenSource();
        var cancelled = await InvokeUntilWriteStallsAsync(client, local, shape, cancellation.Token);
        var other = client.InvokeAsync<int, int>("Work", "Echo", 42);

        cancellation.Cancel();

        // The remote still does not read, so the calls must not wait for the write either.
        foreach (var call in cancelled)
        {
            var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call.WaitAsync(TestTimeout));
            Assert.Equal(cancellation.Token, error.CancellationToken);
        }

        Assert.True(client.IsConnected);
        Assert.False(other.IsCompleted);

        await using var remote = RpcPeer.Over(remoteChannel, new MessagePackRpcSerializer())
            .Provide(new WorkDispatcher())
            .Start();

        Assert.Equal(42, await other.WaitAsync(TestTimeout));
        Assert.Equal(43, await client.InvokeAsync<int, int>("Work", "Echo", 43).WaitAsync(TestTimeout));
    }

    [Fact]
    public async Task A_cancel_frame_follows_only_a_request_that_was_written()
    {
        var (local, remote) = await ConnectTcpAsync();
        await using var remoteOwner = remote;
        await using var client = RpcPeer.Over(local, new MessagePackRpcSerializer()).Start();
        using var cancellation = new CancellationTokenSource();
        var calls = await InvokeUntilWriteStallsAsync(client, local, "task-response", cancellation.Token);
        calls.Add(Invoke(client, "task-response", cancellation.Token));
        cancellation.Cancel();
        foreach (var call in calls)
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call.WaitAsync(TestTimeout));
        }

        // The last call never got its turn to write, so the remote must not hear of it.
        var requests = new List<int>();
        var cancels = new List<int>();
        while (requests.Count < calls.Count - 1 || cancels.Count < requests.Count)
        {
            using var frame = await remote.ReceiveAsync().WaitAsync(TestTimeout);
            Assert.True(MessageFramer.TryReadFrameHeader(frame.Memory, out var messageId, out var type));
            (type == MessageType.Request ? requests : cancels).Add(messageId);
        }

        Assert.Equal(calls.Count - 1, requests.Count);
        Assert.Equal(requests.Order(), cancels.Order());
        Assert.True(client.IsConnected);
    }

    /// <summary>Some platforms buffer a whole large frame, so calls are made until one write stays in progress.</summary>
    private static async Task<List<Task>> InvokeUntilWriteStallsAsync(
        RpcPeer peer,
        IValidatedSerialFrameChannel channel,
        string shape,
        CancellationToken ct)
    {
        var calls = new List<Task>();
        while (calls.Count < 32)
        {
            calls.Add(Invoke(peer, shape, ct));
            var stalledChecks = 0;
            do
            {
                await Task.Delay(20, CancellationToken.None);
                stalledChecks++;
            }
            while (channel.HasWriteInProgress && stalledChecks < 25);

            if (channel.HasWriteInProgress)
            {
                return calls;
            }
        }

        throw new InvalidOperationException("The remote that does not read never stalled a write.");
    }

    private static Task Invoke(RpcPeer peer, string shape, CancellationToken ct) => shape switch
    {
        "task-response" => peer.InvokeAsync<byte[], int>("Work", "Hold", LargeRequest, ct),
        "task-no-response" => peer.InvokeAsync("Work", "Hold", LargeRequest, ct),
        "pooled-response" => peer.InvokeValueAsync<byte[], int>("Work", "Hold", LargeRequest, ct).AsTask(),
        "pooled-no-response" => peer.InvokeValueAsync("Work", "Hold", LargeRequest, ct).AsTask(),
        "upload" => InvokeUploadAsync(peer, ct),
        _ => throw new ArgumentOutOfRangeException(nameof(shape), shape, null),
    };

    private static async Task InvokeUploadAsync(RpcPeer peer, CancellationToken ct)
    {
        var handle = peer.ReserveStream(RpcStreamKind.Binary);
        await peer.InvokeAsync(
            "Work",
            "Hold",
            LargeRequest,
            [RpcStreamAttachment.FromStream(handle, new MemoryStream([1, 2, 3]))],
            ct);
    }

    private static async Task<(IValidatedSerialFrameChannel Local, IRpcChannel Remote)> ConnectTcpAsync()
    {
        var pair = await TcpSendTestPair.CreateAsync();
        return (pair.Connection, new TcpConnection(pair.Peer));
    }

    private static async Task<(IValidatedSerialFrameChannel Local, IRpcChannel Remote)> ConnectPipeAsync()
    {
        var name = $"dotboxd-cancel-{Guid.NewGuid():N}";
        var server = new NamedPipeServerStream(
            name,
            PipeDirection.InOut,
            maxNumberOfServerInstances: 1,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous);
        var client = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        var accepting = server.WaitForConnectionAsync();
        await client.ConnectAsync().WaitAsync(TestTimeout);
        await accepting.WaitAsync(TestTimeout);
        return (new StreamConnection(client), new StreamConnection(server));
    }

    private sealed class WorkDispatcher : IServiceDispatcher
    {
        public string ServiceName => "Work";

        public async Task DispatchAsync(
            string method,
            ReadOnlyMemory<byte> payload,
            ISerializer serializer,
            IInstanceRegistry registry,
            IBufferWriter<byte> output,
            CancellationToken ct = default)
        {
            if (method == "Echo")
            {
                serializer.Serialize(output, serializer.Deserialize<int>(payload));
                return;
            }

            await Task.Delay(Timeout.InfiniteTimeSpan, ct);
        }
    }
}
