using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Threading.Channels;
using DotBoxD.Services.Transport;

namespace DotBoxD.Services.Tests.Transport.Security;

/// <summary>
/// Application-owned mutual-TLS listener built only from public .NET and DotBoxD API. A connection reaches
/// <see cref="AcceptAsync"/>, and therefore <c>RpcHost</c> or <c>PluginConnectionHost</c>, only after its
/// certificate was validated and mapped to a principal. One instance is started and stopped once.
/// This is the code published on the "Transport security" documentation page; a test keeps the two identical.
/// </summary>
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
    /// The server certificate and the trust policy for client certificates, with certificate downloads
    /// and session resumption disabled.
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

            _ = AuthenticateAndReleaseSlotAsync(client);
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

            await _authenticated.Writer
                .WriteAsync(new StreamConnection(stream, principal), _stopping.Token)
                .ConfigureAwait(false);
        }
        catch
        {
            await stream.DisposeAsync().ConfigureAwait(false);
            throw;
        }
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
