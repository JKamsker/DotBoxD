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

    private sealed class UnmeasuredSerializer : ISerializer
    {
        public void Serialize<T>(IBufferWriter<byte> writer, T value) => throw new NotSupportedException();

        public T Deserialize<T>(ReadOnlyMemory<byte> data) => throw new NotSupportedException();

        public object? Deserialize(ReadOnlyMemory<byte> data, Type type) => throw new NotSupportedException();
    }
}
