using DotBoxD.Services.Diagnostics;
using DotBoxD.Services.Peer;
using DotBoxD.Services.Serialization;
using DotBoxD.Services.Transport;

namespace DotBoxD.Services.Server;

/// <summary>
/// Accepts connections from a listener and turns each one into an <see cref="RpcPeer"/>. The
/// accept loop that used to live inside the server now lives here, and its output is peers:
/// because each connection is a full peer, a host can both provide services to and call back
/// into the peers that connect to it.
/// </summary>
public sealed partial class RpcHost : IAsyncDisposable
{
    private readonly IServerTransport _listener;
    private readonly ISerializer _serializer;
    private readonly RpcHostPeerOptionsSource _options;
    private readonly RpcHostAcceptLoop _acceptLoop;
    private readonly object _lifecycleLock = new();
    private readonly RpcHostPeerConfiguration _configure = new();
    private readonly RpcHostPeerAdmission _admission;
    private readonly RpcHostPeerCollection _peers = new();
    private readonly RpcHostDisposalContext _disposalContext = new();
    private readonly RpcHostListenerStop _listenerStop = new();
    private CancellationTokenSource? _cts;
    private Task? _acceptTask;
    private Task? _stopTask;
    private Task? _disposeTask;
    private bool _starting;
    private int _disposed;

    // Test seam: invoked after _listener.StartAsync succeeds but before StartAsync's second
    // lifecycle lock. Null (inert) in production. Lets a test deterministically run StopCoreAsync
    // to completion in the gap so the second lock observes a cleared _cts.
    internal Func<Task>? _onListenerStartedForTest;
    internal Func<IRpcChannel, RpcPeer>? _peerFactoryForTest;

    private RpcHost(IServerTransport listener, ISerializer serializer, RpcHostPeerOptionsSource options)
    {
        _listener = listener;
        _serializer = serializer;
        _options = options;
        _admission = new RpcHostPeerAdmission(options.HostOptions.MaxAcceptedPeers);
        _acceptLoop = new RpcHostAcceptLoop(listener, AddPeerAsync, RaiseAcceptError);
    }

    /// <summary>Creates a host that turns every accepted connection into a peer.</summary>
    /// <remarks>Connections share <paramref name="options"/>, so it must not carry capability state; bind that
    /// per connection with the peer options factory overload. Options the serializer cannot enforce throw here,
    /// not on every accepted connection.</remarks>
    public static RpcHost Listen(IServerTransport listener, ISerializer serializer, RpcPeerOptions? options = null)
        => new(
            listener ?? throw new ArgumentNullException(nameof(listener)),
            serializer ?? throw new ArgumentNullException(nameof(serializer)),
            RpcHostPeerOptionsSource.Shared(options ?? new RpcPeerOptions(), serializer, nameof(options)));

    /// <summary>
    /// Creates a host that asks <paramref name="peerOptionsFactory"/> for the options of each accepted
    /// connection before its peer is created. The factory receives the connection, so it can authenticate
    /// it and return options bound to that party's own capability session and policy. It runs after peer
    /// admission, and its token is cancelled when the host stops. A throwing factory rejects the connection
    /// and raises <see cref="AcceptError"/>. <paramref name="hostOptions"/> supplies host-level settings such as
    /// <see cref="RpcPeerOptions.MaxAcceptedPeers"/> and must not carry capability state. Returning the same
    /// options for every connection explicitly opts in to sharing them.
    /// </summary>
    public static RpcHost Listen(
        IServerTransport listener,
        ISerializer serializer,
        RpcPeerOptions? hostOptions,
        Func<IRpcChannel, CancellationToken, ValueTask<RpcPeerOptions>> peerOptionsFactory)
        => new(
            listener ?? throw new ArgumentNullException(nameof(listener)),
            serializer ?? throw new ArgumentNullException(nameof(serializer)),
            RpcHostPeerOptionsSource.PerConnection(
                hostOptions ?? new RpcPeerOptions(),
                peerOptionsFactory ?? throw new ArgumentNullException(nameof(peerOptionsFactory)),
                nameof(hostOptions)));

    /// <summary>Registers configuration that runs for every accepted peer before its read loop
    /// starts. Use it to <see cref="RpcPeer.Provide{TService}(TService)"/> exports (and optionally
    /// <see cref="RpcPeer.Get{TService}"/> proxies to call the peer back).</summary>
    /// <remarks>
    /// Services provided here are callable by any accepted peer. DotBoxD does not add
    /// authentication or authorization; enforce access control at the transport or application
    /// layer.
    /// </remarks>
    public RpcHost ForEachPeer(Action<RpcPeer> configure)
    {
        if (configure is null)
        {
            throw new ArgumentNullException(nameof(configure));
        }

        lock (_lifecycleLock)
        {
            if (Volatile.Read(ref _disposed) != 0)
            {
                throw new ObjectDisposedException(nameof(RpcHost));
            }

            _configure.Add(configure);
        }

        return this;
    }

    /// <summary>Raised after a connection is accepted and configured.</summary>
    public event EventHandler<RpcPeerEventArgs>? PeerConnected;

    /// <summary>Raised when an accepted peer's read loop ends.</summary>
    public event EventHandler<RpcPeerEventArgs>? PeerDisconnected;

    /// <summary>Raised when the host accept loop catches a non-cancellation exception.</summary>
    public event EventHandler<RpcHostErrorEventArgs>? AcceptError;

    private async Task AddPeerAsync(IRpcChannel connection)
    {
        var accepted = await TryCreatePeerAsync(connection).ConfigureAwait(false);
        if (accepted is null)
        {
            return;
        }

        var (peer, admission) = accepted;
        var configure = _configure.Snapshot();
        if (!await TryConfigurePeerAsync(peer, admission, configure).ConfigureAwait(false))
        {
            return;
        }

        peer.Disconnected += OnPeerDisconnected;
        peer.SetDisposedCallback(OnPeerDisposed);
        if (!TryRegisterPeer(peer, admission))
        {
            await DisposeUnregisteredPeerAsync(peer, admission).ConfigureAwait(false);
            return;
        }

        await StartRegisteredPeerAsync(peer).ConfigureAwait(false);
    }

    private async ValueTask<AcceptedPeer?> TryCreatePeerAsync(IRpcChannel connection)
    {
        if (!_admission.TryAcquire(out var admission))
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            return null;
        }

        try
        {
            var peer = _peerFactoryForTest?.Invoke(connection) ?? RpcPeer.Over(
                connection,
                _serializer,
                await _options.CreateAsync(connection, CurrentRunToken()).ConfigureAwait(false));
            return new AcceptedPeer(peer, admission);
        }
        catch
        {
            admission.Dispose();
            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private async ValueTask<bool> TryConfigurePeerAsync(
        RpcPeer peer,
        RpcHostPeerAdmission.RpcHostPeerAdmissionLease admission,
        IReadOnlyList<Action<RpcPeer>> configure)
    {
        try
        {
            foreach (var configurePeer in configure)
            {
                configurePeer(peer);
            }

            return true;
        }
        catch (Exception ex)
        {
            RpcDiagnostics.Report("Accepted peer configuration failed", ex);
            RpcEventHandlerInvoker.Raise(AcceptError, this, new RpcHostErrorEventArgs(ex));
            admission.Dispose();
            try
            {
                await peer.DisposeAsync().ConfigureAwait(false);
            }
            catch
            {
            }

            return false;
        }
    }

    private bool TryRegisterPeer(RpcPeer peer, RpcHostPeerAdmission.RpcHostPeerAdmissionLease admission)
    {
        lock (_lifecycleLock)
        {
            // Only register a peer the host will still manage. StopCoreAsync drains in-flight
            // hand-offs before CloseAllAsync, so a peer registered here is guaranteed to be closed by
            // the host; one rejected here (the host is stopping/stopped/disposed) is disposed below
            // instead of leaking its channel and read loop past shutdown.
            return Volatile.Read(ref _disposed) == 0 &&
                _stopTask is null &&
                _cts is not null &&
                _peers.TryAdd(peer, admission);
        }
    }

    private async ValueTask DisposeUnregisteredPeerAsync(
        RpcPeer peer,
        RpcHostPeerAdmission.RpcHostPeerAdmissionLease admission)
    {
        peer.Disconnected -= OnPeerDisconnected;
        admission.Dispose();
        await peer.DisposeAsync().ConfigureAwait(false);
    }

    private async ValueTask StartRegisteredPeerAsync(RpcPeer peer)
    {
        // Raise PeerConnected BEFORE starting the read loop. peer.Start() launches the read loop,
        // which on an already-closed channel immediately fires Disconnected -> PeerDisconnected; doing
        // it before this event could surface PeerDisconnected ahead of PeerConnected for the same peer.
        // StopCoreAsync.DrainInFlightAsync awaits this hand-off, so the peer is still started before
        // the host drains and closes its peers.
        try
        {
            RpcEventHandlerInvoker.Raise(PeerConnected, this, new RpcPeerEventArgs(peer));
            peer.Start();
        }
        catch (ObjectDisposedException)
        {
            // A PeerConnected handler disposed the peer (a documented access-control gesture). peer.Start()
            // then throws on the disposed peer — this is not an accept/transport failure, so do NOT raise
            // AcceptError. Unsubscribe and drop it from the host's collection (the read loop never started,
            // so OnPeerDisconnected will never run to do this); DisposeAsync is idempotent and awaits the
            // handler-started cleanup if it is already in flight.
            peer.Disconnected -= OnPeerDisconnected;
            _peers.Remove(peer);
            await peer.DisposeAsync().ConfigureAwait(false);
        }
        catch
        {
            peer.Disconnected -= OnPeerDisconnected;
            _peers.Remove(peer);
            await peer.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    // Stop cancels this token before it drains in-flight hand-offs, so a factory cannot stall shutdown.
    private CancellationToken CurrentRunToken()
    {
        lock (_lifecycleLock)
        {
            // An assigned source is disposed only after cancellation, so Token is read from a live source.
            return _cts is { IsCancellationRequested: false } cts ? cts.Token : new CancellationToken(canceled: true);
        }
    }

    private sealed record AcceptedPeer(
        RpcPeer Peer,
        RpcHostPeerAdmission.RpcHostPeerAdmissionLease Admission);

    private void RaiseAcceptError(Exception ex) =>
        RpcEventHandlerInvoker.Raise(AcceptError, this, new RpcHostErrorEventArgs(ex));

    // A locally disposed peer does not raise Disconnected, so this is what frees its slot then.
    private void OnPeerDisposed(RpcPeer peer)
    {
        peer.Disconnected -= OnPeerDisconnected;
        _peers.Remove(peer);
    }

    private void OnPeerDisconnected(object? sender, RpcDisconnectedEventArgs args)
    {
        if (sender is not RpcPeer peer)
        {
            return;
        }

        peer.Disconnected -= OnPeerDisconnected;
        var cleanup = _peers.BeginCleanup();
        _peers.Remove(peer);
        try
        {
            RpcEventHandlerInvoker.Raise(PeerDisconnected, this, new RpcPeerEventArgs(peer));
        }
        finally
        {
            // Dispose off the read-loop callback so DisposeAsync can await the now-completing loop
            // without deadlocking on itself.
            _peers.CompleteCleanupInBackground(peer, cleanup);
        }
    }

}
