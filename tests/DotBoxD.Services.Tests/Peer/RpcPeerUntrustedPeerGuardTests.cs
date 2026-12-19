using System.Buffers;
using DotBoxD.Codecs.MessagePack;
using DotBoxD.Services.Diagnostics;
using DotBoxD.Services.Peer;
using DotBoxD.Services.Serialization;
using DotBoxD.Services.Server;
using DotBoxD.Services.Tests.Coverage.Core;
using DotBoxD.Services.Tests.Support;
using Xunit;

namespace DotBoxD.Services.Tests.Peer;

/// <summary>
/// Limits meant for an untrusted remote must not quietly switch themselves off, and text the remote chooses must not
/// reach the host's exceptions, logs and traces at whatever size the remote picked.
/// </summary>
public sealed class RpcPeerUntrustedPeerGuardTests
{
    [Fact]
    public async Task A_decoded_element_budget_the_serializer_cannot_measure_is_refused()
    {
        await using var channel = new ScriptedConnection();
        var options = new RpcPeerOptions { MaxInboundDecodedElements = 1_000 };

        var error = Assert.Throws<ArgumentException>(() => RpcPeer.Over(channel, new UnmeasuredSerializer(), options));
        Assert.Contains(nameof(IPayloadElementBudget), error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_decoded_element_budget_is_accepted_with_a_serializer_that_measures_it()
    {
        await using var channel = new ScriptedConnection();
        await using var peer = RpcPeer.Over(channel, new MessagePackRpcSerializer(), new RpcPeerOptions { MaxInboundDecodedElements = 1_000 });

        Assert.NotNull(peer);
    }

    [Fact]
    public async Task A_host_whose_shared_options_the_serializer_cannot_enforce_fails_to_listen()
    {
        var transport = new FailingStartServerTransport(new InvalidOperationException("Listen must not start."));
        var options = new RpcPeerOptions { MaxInboundDecodedElements = 1_000 };

        var error = Assert.Throws<ArgumentException>(() => RpcHost.Listen(transport, new UnmeasuredSerializer(), options));

        Assert.Equal("options", error.ParamName);
        Assert.Contains(nameof(IPayloadElementBudget), error.Message, StringComparison.Ordinal);
        await using var measured = RpcHost.Listen(transport, new MessagePackRpcSerializer(), options);
        Assert.Equal(0, transport.StartCalls);
    }

    [Fact]
    public async Task A_host_with_per_connection_options_still_checks_them_per_connection()
    {
        var transport = new FailingStartServerTransport(new InvalidOperationException("Listen must not start."));

        // The factory's options are only known per connection, where RpcPeer.Over checks them.
        await using var host = RpcHost.Listen(
            transport,
            new UnmeasuredSerializer(),
            hostOptions: null,
            (_, _) => new ValueTask<RpcPeerOptions>(new RpcPeerOptions { MaxInboundDecodedElements = 1_000 }));

        Assert.Equal(0, transport.StartCalls);
    }

    [Fact]
    public async Task Without_a_budget_any_serializer_is_accepted()
    {
        await using var channel = new ScriptedConnection();
        await using var peer = RpcPeer.Over(channel, new UnmeasuredSerializer());

        Assert.NotNull(peer);
    }

    [Fact]
    public void Remote_error_text_is_cut_like_the_errors_this_peer_sends()
    {
        var error = RpcErrors.FromRemote(new string('m', 1_000_000), new string('t', 1_000_000), "fallback");

        Assert.Equal(RpcErrors.MaxReflectedValueLength, error.Message.Length);
        Assert.Equal(RpcErrors.MaxReflectedValueLength, error.RemoteExceptionType.Length);
        Assert.Equal("fallback", RpcErrors.FromRemote(null, null, "fallback").Message);
        Assert.Equal("Unknown", RpcErrors.FromRemote(null, null, "fallback").RemoteExceptionType);
    }

    // A remote that stops reading blocks the write in progress; every later send waits behind it holding its frame.
    // Frames the peer owes by protocol are sent whether or not anyone awaits them, so the backlog had no bound.
    [Fact]
    public async Task A_remote_that_stops_reading_is_disconnected_once_too_many_frames_wait_for_it()
    {
        await using var channel = new StalledConnection();
        var peer = RpcPeer.Over(channel, new MessagePackRpcSerializer(), new RpcPeerOptions { MaxPendingOutboundFrames = 3 });
        var disconnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        peer.Disconnected += (_, _) => disconnected.TrySetResult();
        peer.Start();

        var parked = Enumerable.Range(0, 3).Select(_ => peer.InvokeAsync<int>("Service", "Method")).ToArray();
        var refused = await Assert.ThrowsAsync<DotBoxD.Services.Exceptions.ServiceConnectionException>(
            () => peer.InvokeAsync<int>("Service", "Method"));

        Assert.Contains("not reading", refused.Message, StringComparison.Ordinal);
        await disconnected.Task.WaitAsync(TimeSpan.FromSeconds(10));
        foreach (var call in parked)
        {
            await Assert.ThrowsAnyAsync<Exception>(() => call.WaitAsync(TimeSpan.FromSeconds(10)));
        }

        Assert.All(parked, call => Assert.IsNotType<TimeoutException>(call.Exception!.GetBaseException()));
    }

    // Closing a channel does not always end a read in progress (synchronous pipes, a stream the connection does not
    // own). The disconnect must not wait for that read to return.
    [Fact]
    public async Task A_stalled_remote_is_disconnected_even_when_closing_the_channel_does_not_end_the_read()
    {
        await using var channel = new StalledConnection(readEndsOnClose: false);
        var peer = RpcPeer.Over(channel, new MessagePackRpcSerializer(), new RpcPeerOptions { MaxPendingOutboundFrames = 2 });
        var disconnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        peer.Disconnected += (_, _) => disconnected.TrySetResult();
        peer.Start();

        var parked = Enumerable.Range(0, 2).Select(_ => peer.InvokeAsync<int>("Service", "Method")).ToArray();
        await Assert.ThrowsAsync<DotBoxD.Services.Exceptions.ServiceConnectionException>(() => peer.InvokeAsync<int>("Service", "Method"));

        await disconnected.Task.WaitAsync(TimeSpan.FromSeconds(10));
        foreach (var call in parked)
        {
            await Assert.ThrowsAnyAsync<Exception>(() => call.WaitAsync(TimeSpan.FromSeconds(10)));
        }

        channel.ReleaseRead();
    }

    [Fact]
    public async Task Without_a_backlog_limit_sends_to_a_stalled_remote_wait_as_before()
    {
        await using var channel = new StalledConnection();
        await using var peer = RpcPeer.Over(channel, new MessagePackRpcSerializer());
        peer.Start();

        var calls = Enumerable.Range(0, 8).Select(_ => peer.InvokeAsync<int>("Service", "Method")).ToArray();
        await Task.Delay(50);

        Assert.All(calls, call => Assert.False(call.IsCompleted));
    }

    // Routing names are decoded before any dispatch limit applies and kept while the request is queued.
    [Fact]
    public void A_request_whose_service_method_or_instance_name_is_over_long_is_not_decoded()
    {
        var serializer = new MessagePackRpcSerializer();
        var longName = new string('n', 4_096);

        Assert.Equal("Service", RoundTrip(new DotBoxD.Services.Protocol.RpcRequest { MessageId = 1, ServiceName = "Service", MethodName = "Method" }).ServiceName);
        Assert.ThrowsAny<Exception>(() => RoundTrip(new DotBoxD.Services.Protocol.RpcRequest { MessageId = 1, ServiceName = longName, MethodName = "Method" }));
        Assert.ThrowsAny<Exception>(() => RoundTrip(new DotBoxD.Services.Protocol.RpcRequest { MessageId = 1, ServiceName = "Service", MethodName = longName }));
        Assert.ThrowsAny<Exception>(() => RoundTrip(
            new DotBoxD.Services.Protocol.RpcRequest { MessageId = 1, ServiceName = "Service", MethodName = "Method", InstanceId = longName }));

        DotBoxD.Services.Protocol.RpcRequest RoundTrip(DotBoxD.Services.Protocol.RpcRequest request)
        {
            var buffer = new ArrayBufferWriter<byte>();
            serializer.Serialize(buffer, request);
            return serializer.Deserialize<DotBoxD.Services.Protocol.RpcRequest>(buffer.WrittenMemory);
        }
    }

    /// <summary>A connection whose remote end never reads: every send waits until the connection is disposed.</summary>
    private sealed class StalledConnection(bool readEndsOnClose = true) : DotBoxD.Services.Transport.IRpcChannel
    {
        private readonly TaskCompletionSource<DotBoxD.Services.Buffers.Payload> _closed =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource<DotBoxD.Services.Buffers.Payload> _read =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool IsConnected => !_closed.Task.IsCompleted;

        public string RemoteEndpoint => "stalled://remote";

        public async Task SendAsync(ReadOnlyMemory<byte> data, CancellationToken ct = default)
        {
            await _closed.Task.WaitAsync(ct).ConfigureAwait(false);
            throw new IOException("The connection was closed.");
        }

        // Like a blocking pipe read: with readEndsOnClose false, neither closing nor cancelling ends it.
        public Task<DotBoxD.Services.Buffers.Payload> ReceiveAsync(CancellationToken ct = default)
            => readEndsOnClose ? _closed.Task.WaitAsync(ct) : _read.Task;

        public void ReleaseRead() => _read.TrySetResult(DotBoxD.Services.Buffers.Payload.Empty);

        public ValueTask DisposeAsync()
        {
            _closed.TrySetResult(DotBoxD.Services.Buffers.Payload.Empty);
            return default;
        }
    }

    private sealed class UnmeasuredSerializer : ISerializer
    {
        public void Serialize<T>(IBufferWriter<byte> writer, T value) => throw new NotSupportedException();

        public T Deserialize<T>(ReadOnlyMemory<byte> data) => throw new NotSupportedException();

        public object? Deserialize(ReadOnlyMemory<byte> data, Type type) => throw new NotSupportedException();
    }
}
