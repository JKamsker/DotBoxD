using System.Net;
using System.Net.Sockets;
using System.Threading.Channels;
using DotBoxD.Services.Protocol;
using Xunit;

namespace DotBoxD.Services.Tests.Transport.Security;

public sealed class TlsTransportLifecycleTests : TlsTransportTestBase
{
    [Fact]
    public async Task Silent_client_does_not_block_others()
    {
        await using var transport = await StartTransportAsync(TimeSpan.FromMinutes(5));
        using var silent = new TcpClient();
        await silent.ConnectAsync(IPAddress.Loopback, transport.LocalEndpoint.Port);

        await using var connection = await ConnectAsync(transport, Alice);
        await using var accepted = await transport.AcceptAsync().WaitAsync(Timeout);

        Assert.Equal("alice", accepted.RemoteEndpoint);
    }

    [Fact]
    public async Task Silent_client_is_closed_after_the_handshake_timeout()
    {
        await using var transport = await StartTransportAsync(TimeSpan.FromMilliseconds(200));
        using var silent = new TcpClient();
        await silent.ConnectAsync(IPAddress.Loopback, transport.LocalEndpoint.Port);

        await Refused.Reader.ReadAsync().AsTask().WaitAsync(Timeout);
        await AssertClosedAsync(silent);
    }

    [Fact]
    public async Task Stop_closes_pending_handshakes()
    {
        await using var transport = await StartTransportAsync(TimeSpan.FromMinutes(5));
        using var silent = new TcpClient();
        await silent.ConnectAsync(IPAddress.Loopback, transport.LocalEndpoint.Port);

        // The silent client was first in line, so once Alice is accepted its handshake has started.
        await using var connection = await ConnectAsync(transport, Alice);
        await using var accepted = await transport.AcceptAsync().WaitAsync(Timeout);
        await transport.StopAsync().WaitAsync(Timeout);

        await AssertClosedAsync(silent);
        await Assert.ThrowsAsync<ChannelClosedException>(() => transport.AcceptAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => transport.StartAsync());
    }

    [Fact]
    public async Task Stop_closes_connections_nobody_accepted()
    {
        await using var transport = await StartTransportAsync();
        await using var first = await ConnectAsync(transport, Alice);
        await using var second = await ConnectAsync(transport, Alice);
        await using var accepted = await transport.AcceptAsync().WaitAsync(Timeout);

        // The client is done before the server has queued the connection; let the second one get there.
        await Task.Delay(TimeSpan.FromMilliseconds(500));
        await transport.StopAsync().WaitAsync(Timeout);

        // Either client may be the accepted one, so exactly one of them is closed.
        var closed = await Task.WhenAny(AssertClosedAsync(first), AssertClosedAsync(second));
        await closed;
        Assert.True(accepted.IsConnected);
    }

    [Fact]
    public async Task Accept_before_start_fails()
    {
        await using var transport = CreateTransport();
        await Assert.ThrowsAsync<InvalidOperationException>(() => transport.AcceptAsync());
    }

    [NonWindowsFact("On Windows .NET would leave the intermediate in this user's certificate store.")]
    public async Task Client_with_an_intermediate_certificate_can_reconnect()
    {
        using var intermediate = new TestCertificateAuthority(Authority);
        var certificate = intermediate.IssueClient("alice");
        await using var transport = await StartTransportAsync();
        using var frame = MessageFramer.FrameToPayload(1, MessageType.Cancel, []);

        for (var attempt = 0; attempt < 4; attempt++)
        {
            await using var connection = await TlsClient.ConnectAsync(
                "127.0.0.1", transport.LocalEndpoint.Port, intermediate.ClientOptions(certificate), Timeout);
            await using var accepted = await transport.AcceptAsync().WaitAsync(Timeout);

            // Reading is what hands the client a session ticket, if the server sends one.
            await accepted.SendAsync(frame.Memory);
            using var received = await connection.ReceiveAsync().WaitAsync(Timeout);
            Assert.Equal(frame.Length, received.Length);
        }
    }

    [Fact]
    public async Task Idle_timeout_is_configurable()
    {
        await using var transport = CreateTransport(
            Authority.ServerOptions(ServerCertificate), frameReadIdleTimeout: TimeSpan.FromMilliseconds(200));
        await transport.StartAsync();
        await using var connection = await ConnectAsync(transport, Alice);
        await using var accepted = await transport.AcceptAsync().WaitAsync(Timeout);

        // An idle limit surfaces as an IOException, and RpcPeer then closes the channel.
        await Assert.ThrowsAsync<IOException>(() => accepted.ReceiveAsync().WaitAsync(Timeout));
    }
}
