using System.Buffers;
using DotBoxD.Codecs.MessagePack;
using DotBoxD.Services.Peer;
using DotBoxD.Services.Protocol;
using DotBoxD.Services.Serialization;
using DotBoxD.Services.Server;
using DotBoxD.Services.Tests.Transport.Send.TcpPooling;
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

    // Larger than what the socket buffers of a remote that is not reading take in.
    private static readonly byte[] LargeRequest = new byte[12 * 1024 * 1024];

    public static TheoryData<string, bool> Shapes()
    {
        var data = new TheoryData<string, bool>();
        foreach (var shape in new[] { "task-response", "task-no-response", "pooled-response", "pooled-no-response" })
        {
            data.Add(shape, false);
            data.Add(shape, true);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Shapes))]
    public async Task Cancelling_a_call_during_its_request_write_keeps_other_calls_working(string shape, bool finiteTimeout)
    {
        await using var pair = await TcpSendTestPair.CreateAsync();
        var options = new RpcPeerOptions
        {
            RequestTimeout = finiteTimeout ? TimeSpan.FromSeconds(30) : Timeout.InfiniteTimeSpan,
            EnableLowAllocationValueTaskInvocations = true,
        };
        await using var client = RpcPeer.Over(pair.Connection, new MessagePackRpcSerializer(), options).Start();
        using var cancellation = new CancellationTokenSource();

        // Some platforms buffer a whole large frame, so several calls make sure that a write stalls.
        var cancelled = Enumerable.Range(0, 4).Select(_ => Invoke(client, shape, cancellation.Token)).ToArray();
        var other = client.InvokeAsync<int, int>("Work", "Echo", 42);
        await Task.Delay(200);
        cancellation.Cancel();

        // The remote still does not read, so the calls must not wait for the write either.
        foreach (var call in cancelled)
        {
            var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call.WaitAsync(TestTimeout));
            Assert.Equal(cancellation.Token, error.CancellationToken);
        }

        Assert.True(client.IsConnected);
        Assert.False(other.IsCompleted);

        await using var remote = RpcPeer.Over(new TcpConnection(pair.Peer), new MessagePackRpcSerializer())
            .Provide(new WorkDispatcher())
            .Start();

        Assert.Equal(42, await other.WaitAsync(TestTimeout));
        Assert.Equal(43, await client.InvokeAsync<int, int>("Work", "Echo", 43).WaitAsync(TestTimeout));
    }

    [Fact]
    public async Task A_cancel_frame_follows_only_a_request_that_was_written()
    {
        await using var pair = await TcpSendTestPair.CreateAsync();
        await using var client = RpcPeer.Over(pair.Connection, new MessagePackRpcSerializer()).Start();
        using var cancellation = new CancellationTokenSource();
        var calls = Enumerable.Range(0, 4)
            .Select(_ => Invoke(client, "task-response", cancellation.Token))
            .ToArray();
        await Task.Delay(200);
        cancellation.Cancel();
        foreach (var call in calls)
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call.WaitAsync(TestTimeout));
        }

        await using var remote = new TcpConnection(pair.Peer);
        var requests = new List<int>();
        var cancels = new List<int>();
        while (requests.Count == 0 || cancels.Count < requests.Count)
        {
            using var frame = await remote.ReceiveAsync().WaitAsync(TestTimeout);
            Assert.True(MessageFramer.TryReadFrameHeader(frame.Memory, out var messageId, out var type));
            (type == MessageType.Request ? requests : cancels).Add(messageId);
        }

        Assert.Equal(requests.Order(), cancels.Order());
        Assert.True(client.IsConnected);
    }

    private static Task Invoke(RpcPeer peer, string shape, CancellationToken ct) => shape switch
    {
        "task-response" => peer.InvokeAsync<byte[], int>("Work", "Hold", LargeRequest, ct),
        "task-no-response" => peer.InvokeAsync("Work", "Hold", LargeRequest, ct),
        "pooled-response" => peer.InvokeValueAsync<byte[], int>("Work", "Hold", LargeRequest, ct).AsTask(),
        "pooled-no-response" => peer.InvokeValueAsync("Work", "Hold", LargeRequest, ct).AsTask(),
        _ => throw new ArgumentOutOfRangeException(nameof(shape), shape, null),
    };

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
