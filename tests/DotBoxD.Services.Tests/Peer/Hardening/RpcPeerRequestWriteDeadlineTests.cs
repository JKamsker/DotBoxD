using DotBoxD.Codecs.MessagePack;
using DotBoxD.Services.Exceptions;
using DotBoxD.Services.Peer;
using Xunit;

namespace DotBoxD.Services.Tests.Peer.Hardening;

/// <summary>
/// The request timeout covers the whole call. It used to start only once the request was written, so a call to a
/// remote that stopped reading (its write parked, or queued behind one that is) waited forever.
/// </summary>
public sealed class RpcPeerRequestWriteDeadlineTests
{
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan Timeout10s = TimeSpan.FromSeconds(10);

    public static TheoryData<string> Shapes => new()
    {
        "task-response",
        "task-no-response",
        "pooled-value-response",
        "pooled-value-no-response",
    };

    [Theory]
    [MemberData(nameof(Shapes))]
    public async Task A_call_whose_request_cannot_be_written_times_out(string shape)
    {
        await using var connection = new StalledWriteConnection();
        await using var peer = RpcPeer.Over(
            connection,
            new MessagePackRpcSerializer(),
            new RpcPeerOptions { RequestTimeout = RequestTimeout, EnableLowAllocationValueTaskInvocations = true });
        peer.Start();

        // The first call's write parks in the transport; the second waits behind it for the send lock.
        var calls = new[] { Invoke(peer, shape), Invoke(peer, shape) };

        foreach (var call in calls)
        {
            var error = await Assert.ThrowsAsync<ServiceTimeoutException>(() => call.WaitAsync(Timeout10s));
            Assert.Contains("Remote.Call", error.Message, StringComparison.Ordinal);
        }

        Assert.Equal(1, connection.WritesStarted);
    }

    [Theory]
    [MemberData(nameof(Shapes))]
    public async Task A_call_whose_request_cannot_be_written_fails_when_the_connection_ends(string shape)
    {
        foreach (var timeout in new[] { Timeout.InfiniteTimeSpan, TimeSpan.FromSeconds(30) })
        {
            await using var connection = new StalledWriteConnection();
            await using var peer = RpcPeer.Over(
                connection,
                new MessagePackRpcSerializer(),
                new RpcPeerOptions { RequestTimeout = timeout, EnableLowAllocationValueTaskInvocations = true });
            peer.Start();
            var calls = new[] { Invoke(peer, shape), Invoke(peer, shape) };

            connection.CloseRemote();

            foreach (var call in calls)
            {
                await Assert.ThrowsAsync<ServiceConnectionException>(() => call.WaitAsync(Timeout10s));
            }
        }
    }

    [Fact]
    public async Task Without_a_request_timeout_a_call_still_waits_for_its_write()
    {
        await using var connection = new StalledWriteConnection();
        await using var peer = RpcPeer.Over(
            connection,
            new MessagePackRpcSerializer(),
            new RpcPeerOptions { RequestTimeout = Timeout.InfiniteTimeSpan });
        peer.Start();

        var call = peer.InvokeAsync<int, int>("Remote", "Call", 1);
        await Task.Delay(RequestTimeout * 2);

        Assert.False(call.IsCompleted);
    }

    private static Task Invoke(RpcPeer peer, string shape) => shape switch
    {
        "task-response" => peer.InvokeAsync<int, int>("Remote", "Call", 1),
        "task-no-response" => peer.InvokeAsync("Remote", "Call", 1),
        "pooled-value-response" => peer.InvokeValueAsync<int, int>("Remote", "Call", 1).AsTask(),
        "pooled-value-no-response" => peer.InvokeValueAsync("Remote", "Call", 1).AsTask(),
        _ => throw new ArgumentOutOfRangeException(nameof(shape), shape, null),
    };
}
