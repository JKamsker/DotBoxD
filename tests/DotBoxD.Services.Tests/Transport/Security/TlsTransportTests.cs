using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Threading.Channels;
using DotBoxD.Codecs.MessagePack;
using DotBoxD.Services.Peer;
using DotBoxD.Services.Protocol;
using DotBoxD.Services.Server;
using DotBoxD.Services.Tests.Support;
using DotBoxD.Services.Transport;
using Xunit;

namespace DotBoxD.Services.Tests.Transport.Security;

public sealed class TlsTransportTests : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    private readonly TestCertificateAuthority _authority = new();
    private readonly Channel<Exception> _refused = Channel.CreateUnbounded<Exception>();
    private readonly X509Certificate2 _serverCertificate;
    private X509Certificate2 _alice;

    public TlsTransportTests()
    {
        _serverCertificate = _authority.IssueServer("localhost");
        _alice = _authority.IssueClient("alice");
    }

    public void Dispose() => _authority.Dispose();

    [Fact]
    public async Task Authenticated_client_calls_a_service_and_the_host_sees_its_principal()
    {
        var principal = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var transport = CreateTransport();
        await using var host = RpcHost
            .Listen(transport, new MessagePackRpcSerializer())
            .ForEachPeer(peer =>
            {
                principal.TrySetResult(peer.RemoteEndpoint);
                peer.ProvideGameService(new TestGameService());
            });
        await host.StartAsync();

        await using var connection = await ConnectAsync(transport, _alice);
        await using var client = RpcPeer
            .Over(connection, new MessagePackRpcSerializer(), new RpcPeerOptions { RequestTimeout = Timeout })
            .Start();

        Assert.NotNull(await client.GetGameService().GetServerStatusAsync());
        Assert.Equal("alice", await principal.Task.WaitAsync(Timeout));
    }

    [Fact]
    public async Task Client_without_a_certificate_is_refused()
    {
        await using var transport = await StartTransportAsync();
        await AssertRefusedAsync(transport, certificate: null);
    }

    [Fact]
    public async Task Client_certificate_from_another_authority_is_refused()
    {
        using var otherAuthority = new TestCertificateAuthority();
        await using var transport = await StartTransportAsync();
        await AssertRefusedAsync(transport, otherAuthority.IssueClient("alice"));
    }

    [Fact]
    public async Task Server_certificate_cannot_be_used_as_a_client_certificate()
    {
        await using var transport = await StartTransportAsync();
        await AssertRefusedAsync(transport, _serverCertificate);
    }

    [Fact]
    public async Task Trusted_certificate_without_a_principal_is_refused()
    {
        await using var transport = await StartTransportAsync();
        await AssertRefusedAsync(transport, _authority.IssueClient("mallory"));
    }

    [Fact]
    public async Task Connection_is_refused_when_the_options_forget_to_require_a_client_certificate()
    {
        var options = _authority.ServerOptions(_serverCertificate);
        options.ClientCertificateRequired = false;
        await using var transport = CreateTransport(options);
        await transport.StartAsync();
        await AssertRefusedAsync(transport, certificate: null);
    }

    [Fact]
    public async Task Client_refuses_a_server_with_another_name()
    {
        await using var transport = await StartTransportAsync();
        await Assert.ThrowsAsync<AuthenticationException>(() => TlsClient.ConnectAsync(
            "127.0.0.1", transport.LocalEndpoint.Port, _authority.ClientOptions(_alice, "wrong.example"), Timeout));
    }

    [Fact]
    public async Task Client_refuses_a_server_from_another_authority()
    {
        using var otherAuthority = new TestCertificateAuthority();
        await using var transport = await StartTransportAsync();
        await Assert.ThrowsAsync<AuthenticationException>(() => TlsClient.ConnectAsync(
            "127.0.0.1", transport.LocalEndpoint.Port, otherAuthority.ClientOptions(_alice), Timeout));
    }

    [Fact]
    public async Task Client_requires_a_server_name_to_validate()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => TlsClient.ConnectAsync(
            "127.0.0.1", 1, _authority.ClientOptions(_alice, serverName: ""), Timeout));
    }

    [Fact]
    public async Task Certificate_cannot_make_the_host_fetch_a_url()
    {
        using var decoy = new TcpListener(IPAddress.Loopback, 0);
        decoy.Start();
        using var otherAuthority = new TestCertificateAuthority();
        var certificate = otherAuthority.IssueClient("alice", $"http://{decoy.LocalEndpoint}/issuer.cer");
        await using var transport = await StartTransportAsync();

        await AssertRefusedAsync(transport, certificate);

        Assert.False(decoy.Pending());
    }

    [Fact]
    public void Options_that_allow_certificate_downloads_are_rejected()
    {
        var options = _authority.ServerOptions(_serverCertificate);
        options.CertificateChainPolicy!.DisableCertificateDownloads = false;
        Assert.Throws<ArgumentException>(() => CreateTransport(options));

        options.CertificateChainPolicy = null;
        Assert.Throws<ArgumentException>(() => CreateTransport(options));
    }

    [Fact]
    public void Options_that_allow_session_resumption_are_rejected()
    {
        var options = _authority.ServerOptions(_serverCertificate);
        options.AllowTlsResume = true;
        Assert.Throws<ArgumentException>(() => CreateTransport(options));
    }

    [Fact]
    public async Task Client_with_an_intermediate_certificate_can_reconnect()
    {
        if (OperatingSystem.IsWindows())
        {
            return; // .NET would leave the intermediate in this user's certificate store.
        }

        using var intermediate = new TestCertificateAuthority(_authority);
        _alice = intermediate.IssueClient("alice");
        await using var transport = await StartTransportAsync();
        using var frame = MessageFramer.FrameToPayload(1, MessageType.Cancel, []);

        for (var attempt = 0; attempt < 4; attempt++)
        {
            await using var connection = await TlsClient.ConnectAsync(
                "127.0.0.1", transport.LocalEndpoint.Port, intermediate.ClientOptions(_alice), Timeout);
            await using var accepted = await transport.AcceptAsync().WaitAsync(Timeout);

            // Reading is what hands the client a session ticket, if the server sends one.
            await accepted.SendAsync(frame.Memory);
            using var received = await connection.ReceiveAsync().WaitAsync(Timeout);
            Assert.Equal(frame.Length, received.Length);
        }
    }

    [Fact]
    public async Task Silent_client_does_not_block_others()
    {
        await using var transport = await StartTransportAsync(TimeSpan.FromMinutes(5));
        using var silent = new TcpClient();
        await silent.ConnectAsync(IPAddress.Loopback, transport.LocalEndpoint.Port);

        await using var connection = await ConnectAsync(transport, _alice);
        await using var accepted = await transport.AcceptAsync().WaitAsync(Timeout);

        Assert.Equal("alice", accepted.RemoteEndpoint);
    }

    [Fact]
    public async Task Silent_client_is_closed_after_the_handshake_timeout()
    {
        await using var transport = await StartTransportAsync(TimeSpan.FromMilliseconds(200));
        using var silent = new TcpClient();
        await silent.ConnectAsync(IPAddress.Loopback, transport.LocalEndpoint.Port);

        await _refused.Reader.ReadAsync().AsTask().WaitAsync(Timeout);
        await AssertClosedAsync(silent);
    }

    [Fact]
    public async Task Stop_closes_pending_handshakes()
    {
        await using var transport = await StartTransportAsync(TimeSpan.FromMinutes(5));
        using var silent = new TcpClient();
        await silent.ConnectAsync(IPAddress.Loopback, transport.LocalEndpoint.Port);

        await transport.StopAsync().WaitAsync(Timeout);

        await AssertClosedAsync(silent);
        await Assert.ThrowsAsync<ChannelClosedException>(() => transport.AcceptAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => transport.StartAsync());
    }

    [Fact]
    public async Task Stop_closes_connections_nobody_accepted()
    {
        await using var transport = await StartTransportAsync();
        await using var first = await ConnectAsync(transport, _alice);
        await using var second = await ConnectAsync(transport, _alice);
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

    private TlsServerTransport CreateTransport(TimeSpan? handshakeTimeout = null) =>
        CreateTransport(_authority.ServerOptions(_serverCertificate), handshakeTimeout);

    private TlsServerTransport CreateTransport(SslServerAuthenticationOptions options, TimeSpan? handshakeTimeout = null) =>
        new(new IPEndPoint(IPAddress.Loopback, 0), options, MapPrincipal)
        {
            HandshakeTimeout = handshakeTimeout ?? Timeout,
            ConnectionRefused = exception => _refused.Writer.TryWrite(exception)
        };

    private async Task<TlsServerTransport> StartTransportAsync(TimeSpan? handshakeTimeout = null)
    {
        var transport = CreateTransport(handshakeTimeout);
        await transport.StartAsync();
        return transport;
    }

    private string? MapPrincipal(X509Certificate2 certificate) =>
        certificate.GetCertHashString(HashAlgorithmName.SHA256) == _alice.GetCertHashString(HashAlgorithmName.SHA256)
            ? "alice"
            : null;

    private Task<StreamConnection> ConnectAsync(TlsServerTransport transport, X509Certificate2? certificate) =>
        TlsClient.ConnectAsync("127.0.0.1", transport.LocalEndpoint.Port, _authority.ClientOptions(certificate), Timeout);

    private async Task AssertRefusedAsync(TlsServerTransport transport, X509Certificate2? certificate)
    {
        // With TLS 1.3 the client finishes its half of the handshake before the server has judged the client
        // certificate, so a refusal can surface either while connecting or on the first read.
        try
        {
            await using var connection = await ConnectAsync(transport, certificate);
            await AssertClosedAsync(connection);
        }
        catch (Exception exception) when (exception is AuthenticationException or IOException)
        {
        }

        Assert.IsAssignableFrom<AuthenticationException>(
            await _refused.Reader.ReadAsync().AsTask().WaitAsync(Timeout));
        using var briefly = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => transport.AcceptAsync(briefly.Token));
    }

    private static async Task AssertClosedAsync(IRpcChannel connection)
    {
        try
        {
            using var payload = await connection.ReceiveAsync().WaitAsync(Timeout);
            Assert.Equal(0, payload.Length);
        }
        catch (IOException)
        {
            // A reset or a TLS alert is as closed as an orderly end of stream.
        }
    }

    private static async Task AssertClosedAsync(TcpClient client)
    {
        try
        {
            Assert.Equal(0, await client.GetStream().ReadAsync(new byte[1]).AsTask().WaitAsync(Timeout));
        }
        catch (IOException)
        {
            // Reset by the server.
        }
    }
}
