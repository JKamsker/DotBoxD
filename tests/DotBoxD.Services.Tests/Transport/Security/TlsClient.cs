using System.Net.Security;
using System.Net.Sockets;
using DotBoxD.Services.Transport;

namespace DotBoxD.Services.Tests.Transport.Security;

/// <summary>
/// Client half of the TLS recipe. Published on the "Transport security" documentation page; a test keeps
/// the two identical.
/// </summary>
public static class TlsClient
{
    /// <summary>Connects, authenticates the server, and returns a channel for <c>RpcPeer.Over</c>.</summary>
    public static async Task<StreamConnection> ConnectAsync(
        string host,
        int port,
        SslClientAuthenticationOptions tls,
        TimeSpan timeout,
        TimeSpan? frameReadIdleTimeout = null,
        CancellationToken ct = default)
    {
        // Without a name there is nothing to check the server certificate against.
        ArgumentException.ThrowIfNullOrEmpty(tls.TargetHost);

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(timeout);
        var client = new TcpClient { NoDelay = true };
        try
        {
            await client.ConnectAsync(host, port, deadline.Token).ConfigureAwait(false);
            EnableKeepAlive(client.Client); // Only now: .NET 9 on Unix cannot connect to a host name afterwards.
            var stream = new SslStream(client.GetStream());
            await stream.AuthenticateAsClientAsync(tls, deadline.Token).ConfigureAwait(false);
            return new StreamConnection(stream, $"{tls.TargetHost}:{port}", frameReadIdleTimeout: frameReadIdleTimeout);
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    // Without traffic, TCP alone never notices that the other machine is gone.
    private static void EnableKeepAlive(Socket socket)
    {
        socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive, true);
        socket.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveTime, 30);
        socket.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveInterval, 5);
        socket.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveRetryCount, 3);
    }
}
