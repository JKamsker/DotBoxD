using System.Net;
using System.Net.Sockets;
using System.Security.Authentication;
using DotBoxD.Codecs.MessagePack;
using DotBoxD.Services.Peer;
using DotBoxD.Services.Server;
using DotBoxD.Services.Tests.Support;
using Xunit;

namespace DotBoxD.Services.Tests.Transport.Security;

public sealed class TlsAuthenticationTests : TlsTransportTestBase
{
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

        // By host name, as in production: that takes another path through Socket than an address does.
        await using var connection = await TlsClient.ConnectAsync(
            "localhost", transport.LocalEndpoint.Port, Authority.ClientOptions(Alice), Timeout);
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
        await AssertRefusedAsync(transport, ServerCertificate);
    }

    [Fact]
    public async Task Trusted_certificate_without_a_principal_is_refused()
    {
        await using var transport = await StartTransportAsync();
        await AssertRefusedAsync(transport, Authority.IssueClient("mallory"));
    }

    [Fact]
    public async Task Connection_is_refused_when_the_options_forget_to_require_a_client_certificate()
    {
        var options = Authority.ServerOptions(ServerCertificate);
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
            "127.0.0.1", transport.LocalEndpoint.Port, Authority.ClientOptions(Alice, "wrong.example"), Timeout));
    }

    [Fact]
    public async Task Client_refuses_a_server_from_another_authority()
    {
        using var otherAuthority = new TestCertificateAuthority();
        await using var transport = await StartTransportAsync();
        await Assert.ThrowsAsync<AuthenticationException>(() => TlsClient.ConnectAsync(
            "127.0.0.1", transport.LocalEndpoint.Port, otherAuthority.ClientOptions(Alice), Timeout));
    }

    [Fact]
    public async Task Client_requires_a_server_name_to_validate()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => TlsClient.ConnectAsync(
            "127.0.0.1", 1, Authority.ClientOptions(Alice, serverName: ""), Timeout));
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
        var options = Authority.ServerOptions(ServerCertificate);
        options.CertificateChainPolicy!.DisableCertificateDownloads = false;
        Assert.Throws<ArgumentException>(() => CreateTransport(options));

        options.CertificateChainPolicy = null;
        Assert.Throws<ArgumentException>(() => CreateTransport(options));
    }

    [Fact]
    public void Options_that_allow_session_resumption_are_rejected()
    {
        var options = Authority.ServerOptions(ServerCertificate);
        options.AllowTlsResume = true;
        Assert.Throws<ArgumentException>(() => CreateTransport(options));
    }

    [Fact]
    public void Options_that_rebuild_the_server_chain_per_connection_are_rejected()
    {
        var options = Authority.ServerOptions(ServerCertificate);
        options.ServerCertificateContext = null;
        options.ServerCertificate = ServerCertificate;
        Assert.Throws<ArgumentException>(() => CreateTransport(options));
    }
}
