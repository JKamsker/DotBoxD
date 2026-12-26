---
title: 'Transport security'
description: 'What each DotBoxD transport protects, and a tested mutual-TLS setup for connections that leave the machine.'
---
A DotBoxD channel carries frames. Whether the other end is who you think it is, and whether anyone can read
along, depends on the transport underneath:

| Transport | Encrypted | Peer authenticated | Use it for |
|---|---|---|---|
| Named pipes (`NamedPipeServerTransport`) | No, but local (see [Windows](#named-pipes)) | Same OS user only (`PipeOptions.CurrentUserOnly`) | Plugins and sidecars on one machine |
| TCP (`TcpServerTransport`) | **No** | **No** | Loopback, or inside a tunnel that does both |
| TLS (the recipe below) | Yes | Yes, with client certificates | Anything that crosses a network |

The frame-read timeout and size limits of these transports bound resource use. They are not authentication.

## The single plugin slot

`PluginConnectionHost` serves **the first peer its transport accepts** and closes every later one. It cannot
tell whether that peer is your plugin:

- Over plain TCP, any process that can reach the port can connect first. It then holds the plugin session with
  every service you provide in `configure`, and your real plugin is turned away.
- Loopback only narrows this to every process, of every user, on the machine.
- Over a named pipe the peer must run as the same OS user, and the pipe name must be hard to guess
  (`dotboxd-` plus a GUID, handed to the plugin when you launch it). That is not a password: any process of that
  user can list the pipe names and connect first.

So let the transport hand over a connection only once the peer has proven who it is. That is what the recipe
does: a refused peer never reaches `PluginConnectionHost` and does not use up the slot.

## Mutual TLS

DotBoxD ships no TLS transport, because certificates and trust are decisions of your application. The two
classes below need only the `DotBoxD.Services` package and .NET 9 or later; the examples also use
`DotBoxD.Codecs.MessagePack` and, for the plugin host, `DotBoxD.Pushdown.Services` (.NET 10). Copy them into your application;
the code is compiled and [tested](https://github.com/JKamsker/DotBoxD/tree/main/tests/DotBoxD.Services.Tests/Transport/Security)
in the DotBoxD repository exactly as shown here.

### Host

```csharp
using System.Collections.Concurrent;
using System.Net;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using DotBoxD.Codecs.MessagePack;
using DotBoxD.Pushdown.Services;
using DotBoxD.Services.Generated;
using DotBoxD.Services.Server;

// Trust only the private CA that issues your plugin certificates, never the machine's public CAs.
var clientTrust = new X509ChainPolicy
{
    TrustMode = X509ChainTrustMode.CustomRootTrust,
    // Refuse to fetch URLs named in a stranger's certificate. Clients must send any intermediate certificates.
    DisableCertificateDownloads = true,
    // Certificates are revoked by removing their hash below, so no handshake waits for a revocation server.
    RevocationMode = X509RevocationMode.NoCheck,
};
clientTrust.CustomTrustStore.Add(pluginAuthority);

// SHA-256 hash (uppercase hex, no separators) -> principal. Any other certificate is refused, even from this CA.
var principals = new ConcurrentDictionary<string, string> { [inventoryPluginSha256] = "inventory-plugin" };

var transport = new TlsServerTransport(
    new IPEndPoint(IPAddress.Any, 7443),
    new SslServerAuthenticationOptions
    {
        // Pass your intermediate certificates instead of null if the server certificate has any.
        ServerCertificateContext = SslStreamCertificateContext.Create(serverCertificate, null, offline: true),
        ClientCertificateRequired = true,
        AllowTlsResume = false,
        CertificateChainPolicy = clientTrust,
    },
    certificate => principals.GetValueOrDefault(certificate.GetCertHashString(HashAlgorithmName.SHA256)))
{
    ConnectionRefused = exception => logger.LogWarning(exception, "Refused a connection"),
};

// One plugin. Map only its certificate above: any principal in the map can take the slot.
await using var plugin = await PluginConnectionHost<MyControlService>.StartAsync(server, transport, Configure);

// Or any number of RPC clients. peer.RemoteEndpoint is the principal:
await using var host = RpcHost
    .Listen(transport, new MessagePackRpcSerializer())
    .ForEachPeer(peer => peer.ProvideMyService(new MyService(caller: peer.RemoteEndpoint)));
await host.StartAsync();
```

Use one of the two: a transport instance belongs to one host.

### Client

```csharp
using System.Net.Security;
using DotBoxD.Codecs.MessagePack;
using DotBoxD.Services.Peer;

await using var connection = await TlsClient.ConnectAsync(
    "host.example.com",
    7443,
    new SslClientAuthenticationOptions
    {
        TargetHost = "host.example.com", // must match the server certificate
        ClientCertificates = [clientCertificate],
        // Built like clientTrust above, but with the CA of the server certificate. Leave unset for a public CA.
        CertificateChainPolicy = serverTrust,
    },
    timeout: TimeSpan.FromSeconds(10));

await using var peer = RpcPeer
    .Over(connection, new MessagePackRpcSerializer(), new RpcPeerOptions { RejectInboundCalls = true })
    .Start();
```

If an intermediate CA issued the client certificate, replace `ClientCertificates` with
`ClientCertificateContext = SslStreamCertificateContext.Create(clientCertificate, intermediates, offline: true)`.

A plugin that uses `RpcMessagePackIpc.ConnectAsync` or a generated plugin server passes
`new SingleConnectionTransport(connection, ownsConnection: true)` as its transport.

### `TlsServerTransport`

```csharp
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Threading.Channels;
using DotBoxD.Services.Transport;

public sealed class TlsServerTransport : IServerTransport
{
    private const int MaxPendingHandshakes = 64;

    private readonly TcpListener _listener;
    private readonly SslServerAuthenticationOptions _tls;
    private readonly Func<X509Certificate2, string?> _mapPrincipal;
    private readonly SemaphoreSlim _handshakeSlots = new(MaxPendingHandshakes);
    private readonly Channel<IRpcChannel> _authenticated = Channel.CreateBounded<IRpcChannel>(MaxPendingHandshakes);
    private readonly CancellationTokenSource _stopping = new();
    private readonly object _lifecycle = new();
    private Task? _acceptLoop;
    private Task? _stopped;

    /// <summary>Creates the listener; it accepts nothing before <see cref="StartAsync"/>.</summary>
    /// <param name="endpoint">The interface and port to listen on.</param>
    /// <param name="tls">
    /// The server certificate context and the trust policy for client certificates, with certificate
    /// downloads and session resumption disabled.
    /// </param>
    /// <param name="mapPrincipal">
    /// Maps a certificate that passed <paramref name="tls"/> validation to an application principal, or
    /// returns null to refuse it. The principal becomes the peer's <c>RemoteEndpoint</c>. Handshakes call
    /// this concurrently.
    /// </param>
    public TlsServerTransport(
        IPEndPoint endpoint,
        SslServerAuthenticationOptions tls,
        Func<X509Certificate2, string?> mapPrincipal)
    {
        // Otherwise a client can name a URL in its certificate that this host fetches before refusing it, and a
        // slow answer outlasts HandshakeTimeout.
        if (tls.CertificateChainPolicy is not { DisableCertificateDownloads: true })
        {
            throw new ArgumentException("Set a CertificateChainPolicy with DisableCertificateDownloads.", nameof(tls));
        }

        // Given only a ServerCertificate, .NET rebuilds its chain, possibly downloading issuers, for every connection.
        if (tls.ServerCertificateContext is null)
        {
            throw new ArgumentException("Set ServerCertificateContext instead of ServerCertificate.", nameof(tls));
        }

        // A resumed session does not carry the client's intermediate certificates, so a reconnect would be refused.
        if (tls.AllowTlsResume)
        {
            throw new ArgumentException("Set AllowTlsResume to false.", nameof(tls));
        }

        _listener = new TcpListener(endpoint);
        _tls = tls;
        _mapPrincipal = mapPrincipal;
    }

    /// <summary>A connection that does not finish its handshake in this time is closed.</summary>
    public TimeSpan HandshakeTimeout { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>Closes a connection that receives nothing for this long; null means 30 seconds.</summary>
    public TimeSpan? FrameReadIdleTimeout { get; init; }

    /// <summary>Reports refused connections, for logging. Must not throw; may be called concurrently.</summary>
    public Action<Exception>? ConnectionRefused { get; init; }

    public IPEndPoint LocalEndpoint => (IPEndPoint)_listener.LocalEndpoint;

    public Task StartAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        lock (_lifecycle)
        {
            if (_acceptLoop is not null || _stopped is not null)
            {
                throw new InvalidOperationException("The transport was already started or stopped.");
            }

            _listener.Start();
            _acceptLoop = Task.Run(AcceptLoopAsync, CancellationToken.None);
        }

        return Task.CompletedTask;
    }

    public async Task<IRpcChannel> AcceptAsync(CancellationToken ct = default)
    {
        if (_acceptLoop is null)
        {
            throw new InvalidOperationException("The transport was not started.");
        }

        return await _authenticated.Reader.ReadAsync(ct).ConfigureAwait(false);
    }

    public Task StopAsync(CancellationToken ct = default)
    {
        lock (_lifecycle)
        {
            _stopped ??= Task.Run(StopCoreAsync, CancellationToken.None);
        }

        return _stopped.WaitAsync(ct);
    }

    public async ValueTask DisposeAsync() => await StopAsync().ConfigureAwait(false);

    private async Task AcceptLoopAsync()
    {
        while (!_stopping.IsCancellationRequested)
        {
            // Handshakes run concurrently, so one silent client cannot hold up the others, but their
            // number is bounded, so unauthenticated clients cannot use unlimited memory.
            await _handshakeSlots.WaitAsync(_stopping.Token).ConfigureAwait(false);
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(_stopping.Token).ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                _handshakeSlots.Release();
                if (_stopping.IsCancellationRequested)
                {
                    return;
                }

                // For example a reset before the accept, or no free sockets: back off, then keep listening.
                ConnectionRefused?.Invoke(exception);
                await Task.Delay(TimeSpan.FromMilliseconds(50), _stopping.Token).ConfigureAwait(false);
                continue;
            }

            _ = Task.Run(() => AuthenticateAndReleaseSlotAsync(client), CancellationToken.None);
        }
    }

    private async Task AuthenticateAndReleaseSlotAsync(TcpClient client)
    {
        try
        {
            await AuthenticateAsync(client).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            client.Dispose();
            if (!_stopping.IsCancellationRequested)
            {
                ConnectionRefused?.Invoke(exception);
            }
        }
        finally
        {
            _handshakeSlots.Release();
        }
    }

    private async Task AuthenticateAsync(TcpClient client)
    {
        client.NoDelay = true;
        EnableKeepAlive(client.Client);
        var stream = new SslStream(client.GetStream());
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(_stopping.Token);
            deadline.CancelAfter(HandshakeTimeout);
            await stream.AuthenticateAsServerAsync(_tls, deadline.Token).ConfigureAwait(false);

            // Fails closed when the options do not require a client certificate.
            var principal = stream.RemoteCertificate is X509Certificate2 certificate ? _mapPrincipal(certificate) : null;
            if (principal is null)
            {
                throw new AuthenticationException("The client certificate does not map to an allowed principal.");
            }

            var connection = new StreamConnection(stream, principal, frameReadIdleTimeout: FrameReadIdleTimeout);
            await _authenticated.Writer.WriteAsync(connection, _stopping.Token).ConfigureAwait(false);
        }
        catch
        {
            await stream.DisposeAsync().ConfigureAwait(false);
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

    private async Task StopCoreAsync()
    {
        await _stopping.CancelAsync().ConfigureAwait(false);
        _listener.Stop();
        if (_acceptLoop is not null)
        {
            await _acceptLoop.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }

        // Every slot is free again once the last handshake has ended.
        for (var slot = 0; slot < MaxPendingHandshakes; slot++)
        {
            await _handshakeSlots.WaitAsync().ConfigureAwait(false);
        }

        // Connections nobody accepted are still ours to close.
        _authenticated.Writer.TryComplete();
        while (_authenticated.Reader.TryRead(out var connection))
        {
            await connection.DisposeAsync().ConfigureAwait(false);
        }
    }
}
```

### `TlsClient`

```csharp
using System.Net.Security;
using System.Net.Sockets;
using DotBoxD.Services.Transport;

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
```

### What to know before you change it

- **A connection that receives nothing for 30 seconds is closed**, like on the TCP and pipe transports, and a dropped
  plugin needs a new `PluginConnectionHost`. If your connections sit idle, make a small call every few seconds, or
  set the frame-read idle timeout to `Timeout.InfiniteTimeSpan` on **both** ends. TCP keep-alive then
  still closes an idle connection within about a minute if the other machine disappears. If data was on its way at
  that moment, the operating system's retransmission limit applies instead, which can take many minutes.
- **Never "fix" a certificate error with `RemoteCertificateValidationCallback = (_, _, _, _) => true`.** That
  accepts everyone. Correct the trust store or the name instead, and never retry in plaintext.
- **A valid certificate is identity, not permission.** `mapPrincipal` decides who may connect. What a principal
  may do is still up to the services you provide and the kernel policy you grant.
- **With TLS 1.3 a client can connect successfully and be refused a moment later.** It finishes its half of the
  handshake before the server has checked the client certificate, so the refusal shows up on the first call.
- **Unauthenticated clients can still cost you something.** At most 64 handshakes run at once, each for at most
  `HandshakeTimeout`. Someone who keeps all 64 busy delays real clients, so limit who can reach the port.
- **Removing a hash stops new connections only.** Also close the peer if it is connected at that moment.
- **Online revocation checks can outlast `HandshakeTimeout`.** .NET does not cancel them. If you turn them on, set a
  short `UrlRetrievalTimeout` on the chain policy.
- **Give certificates the right purpose.** .NET checks the extended key usage, so a certificate issued only for
  servers is refused as a client certificate.
- **On Windows, load certificates from a store or a PKCS#12 file.** Its TLS stack cannot use the in-memory key
  that `X509Certificate2.CreateFromPemFile` produces.

If a proxy, service mesh or tunnel such as WireGuard already authenticates and encrypts the connection, plain
`TcpServerTransport` on the tunnel's address is enough. The host then trusts everyone the tunnel lets in.

## Named pipes

`NamedPipeServerTransport` and `NamedPipeClientTransport` always use `PipeOptions.CurrentUserOnly`, on Windows and on
Unix, and there is no switch to turn it off. This separates OS users. It does not separate two processes of the
same user, and on Windows an elevated host also admits other elevated administrators.

On Windows a named pipe can also be opened from another machine over SMB by the same account. DotBoxD does not
encrypt that traffic. Block inbound SMB if the pipe must stay local.

If host and plugin run as different users, neither class fits, because the client also refuses a pipe that another
user owns. Create the pipe streams yourself on both ends:

- The host creates a `NamedPipeServerStream` that admits exactly the plugin's account
  (`NamedPipeServerStreamAcl.Create`, Windows only), waits for the connection, and uses
  `new SingleConnectionServerTransport(new StreamConnection(pipe), ownsConnection: true)`.
- The plugin creates a `NamedPipeClientStream` without `CurrentUserOnly` and uses
  `new SingleConnectionTransport(new StreamConnection(pipe), ownsConnection: true)`. It must check that the host's
  account owns the pipe before it sends anything, or another user can pose as the host by creating the pipe first.

.NET has no such access rules for pipes on Unix, and the steps above are not covered by tests here.
[Mutual TLS](#mutual-tls) over loopback works between users on every system and is tested.

## A transport is not the sandbox

Transport security decides *who* is connected. An authenticated plugin can still be buggy or hostile, so
[kernel policies](/security/sandbox-caveats/) and the choice of services you provide still matter. In particular,
every service passed to `peer.Provide...` is directly callable by the peer, outside the kernel sandbox and
without any capability check.
