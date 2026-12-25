using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Threading.Channels;
using DotBoxD.Services.Transport;
using Xunit;

namespace DotBoxD.Services.Tests.Transport.Security;

/// <summary>A loopback TLS listener that admits validated clients under their subject name, except Mallory.</summary>
public abstract class TlsTransportTestBase : IDisposable
{
    protected static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    private protected TestCertificateAuthority Authority { get; } = new();
    protected Channel<Exception> Refused { get; } = Channel.CreateUnbounded<Exception>();
    protected X509Certificate2 ServerCertificate { get; }
    protected X509Certificate2 Alice { get; }

    protected TlsTransportTestBase()
    {
        ServerCertificate = Authority.IssueServer("localhost");
        Alice = Authority.IssueClient("alice");
    }

    public void Dispose()
    {
        Authority.Dispose();
        GC.SuppressFinalize(this);
    }

    protected TlsServerTransport CreateTransport(TimeSpan? handshakeTimeout = null) =>
        CreateTransport(Authority.ServerOptions(ServerCertificate), handshakeTimeout);

    protected TlsServerTransport CreateTransport(
        SslServerAuthenticationOptions options,
        TimeSpan? handshakeTimeout = null,
        TimeSpan? frameReadIdleTimeout = null) =>
        new(new IPEndPoint(IPAddress.Loopback, 0), options, MapPrincipal)
        {
            HandshakeTimeout = handshakeTimeout ?? Timeout,
            FrameReadIdleTimeout = frameReadIdleTimeout,
            ConnectionRefused = exception => Refused.Writer.TryWrite(exception)
        };

    protected async Task<TlsServerTransport> StartTransportAsync(TimeSpan? handshakeTimeout = null)
    {
        var transport = CreateTransport(handshakeTimeout);
        await transport.StartAsync();
        return transport;
    }

    // Admits every validated certificate except Mallory's, so the other refusals prove that TLS validation did it.
    // An application should map known certificate hashes instead, as the documentation does.
    private static string? MapPrincipal(X509Certificate2 certificate) =>
        certificate.GetNameInfo(X509NameType.SimpleName, forIssuer: false) is var name and not "mallory" ? name : null;

    protected Task<StreamConnection> ConnectAsync(TlsServerTransport transport, X509Certificate2? certificate) =>
        TlsClient.ConnectAsync("127.0.0.1", transport.LocalEndpoint.Port, Authority.ClientOptions(certificate), Timeout);

    protected async Task AssertRefusedAsync(TlsServerTransport transport, X509Certificate2? certificate)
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

        // Usually an AuthenticationException; an IOException if the client's TLS stack hung up first.
        await Refused.Reader.ReadAsync().AsTask().WaitAsync(Timeout);
        using var briefly = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => transport.AcceptAsync(briefly.Token));
    }

    protected static async Task AssertClosedAsync(IRpcChannel connection)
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

    protected static async Task AssertClosedAsync(TcpClient client)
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
