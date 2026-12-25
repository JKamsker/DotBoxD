using DotBoxD.Plugins;
using DotBoxD.Services.Peer;
using DotBoxD.Services.Server;
using DotBoxD.Services.Transport;

namespace DotBoxD.Pushdown.Services;

/// <summary>
/// Accepts ONE plugin connection and owns the per-connection trust-boundary lifecycle: it listens for the
/// connecting peer, mints a <see cref="PluginSession"/> for it, runs <c>configure</c> to provision that peer
/// (provide host services over the session and return the per-connection object callers await), and
/// <b>disposes the session</b> — revoking and unregistering the kernels that peer owned — when the peer
/// disconnects OR the host is stopped/disposed.<para>
/// This is the per-connection IPC ceremony every plugin host used to hand-write. Forgetting the
/// dispose-on-disconnect step silently leaks a peer's kernels, so the framework owns it; the host is left with
/// only the genuinely connection-specific work of choosing which services to provide. The helper is opt-in:
/// everything it does is reproducible with public API (<see cref="RpcMessagePackIpc.Listen"/> with
/// <see cref="PluginPeerOptions.CreateDefault"/> / <see cref="PluginServer.CreateSession()"/> / <c>peer.Provide</c> /
/// <c>peer.Disconnected</c>). Pass the plugin profile explicitly when hand-writing it:
/// <see cref="RpcMessagePackIpc.Listen"/>'s own default is a trusted-peer profile with an unbounded inbound queue.
/// </para>
/// </summary>
/// <remarks>This type does not authenticate that peer: over plain TCP, any process that reaches the port can take the
/// single slot. Pass a transport that accepts only authenticated peers, for example over mutual TLS.</remarks>
/// <typeparam name="TConnection">The per-connection object <c>configure</c> returns (e.g. the control service).</typeparam>
public sealed class PluginConnectionHost<TConnection> : IAsyncDisposable
{
    private readonly TaskCompletionSource<TConnection> _connected =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private readonly TaskCompletionSource _disconnected =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private RpcHost _host = null!;
    private PluginSession? _session;
    private PluginServer? _server;
    private Func<RpcPeer, PluginSession, TConnection>? _configure;
    private PluginSessionOptions? _sessionOptions;
    private int _accepted;
    private int _sessionDisposed;

    private PluginConnectionHost(
        string pipeName,
        PluginServer server,
        Func<RpcPeer, PluginSession, TConnection> configure,
        PluginSessionOptions? sessionOptions)
    {
        PipeName = pipeName;
        _server = server;
        _configure = configure;
        _sessionOptions = sessionOptions;
    }

    /// <summary>The named pipe the plugin peer dials, or empty when started over a non-pipe transport.</summary>
    public string PipeName { get; }

    /// <summary>Completes when a plugin connects, yielding the object <c>configure</c> returned for it; faults if <c>configure</c> throws; cancels if the host is stopped/disposed before any plugin connects.</summary>
    public Task<TConnection> Connected => _connected.Task;

    /// <summary>Completes when the connected plugin drops (after its session has been disposed) OR the host is stopped/disposed.</summary>
    public Task Disconnected => _disconnected.Task;

    /// <summary>
    /// Starts listening on <paramref name="pipeName"/> (a convenience over the transport overload; keeps the
    /// high-entropy pipe-name validation). For the connecting peer the host mints a session and invokes
    /// <paramref name="configure"/>(peer, session) — where the caller provides its host services over the session
    /// and returns the per-connection object surfaced by <see cref="Connected"/>. The session is disposed
    /// automatically when the peer disconnects or the host is stopped/disposed. A <see langword="null"/>
    /// <paramref name="options"/> uses <see cref="PluginPeerOptions.CreateDefault"/>, the bounded profile for an
    /// untrusted plugin peer. Non-null <paramref name="options"/> replace that profile entirely; nothing is merged.
    /// To change only some limits, start from the profile:
    /// <c>new RpcPeerOptions(PluginPeerOptions.CreateDefault()) { ... }</c>.
    /// </summary>
    public static Task<PluginConnectionHost<TConnection>> StartAsync(
        PluginServer server,
        string pipeName,
        Func<RpcPeer, PluginSession, TConnection> configure,
        RpcPeerOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(pipeName);
        return StartCoreAsync(
            server,
            pipeName,
            configure,
            configurePeer => RpcMessagePackIpc.ListenNamedPipe(pipeName, configurePeer, options ?? PluginPeerOptions.CreateDefault()),
            sessionOptions: null);
    }

    /// <summary>
    /// Starts listening on <paramref name="pipeName"/> like
    /// <see cref="StartAsync(PluginServer, string, Func{RpcPeer, PluginSession, TConnection}, RpcPeerOptions?)"/>, but
    /// mints the peer's session with <paramref name="sessionOptions"/> (<see cref="PluginServer.CreateSession(PluginSessionOptions)"/>)
    /// instead of the server's defaults: for example to give this plugin its own
    /// <see cref="PluginSessionOptions.KernelIdNamespace"/>. The options replace the server's default session options.
    /// </summary>
    public static Task<PluginConnectionHost<TConnection>> StartAsync(
        PluginServer server,
        string pipeName,
        PluginSessionOptions sessionOptions,
        Func<RpcPeer, PluginSession, TConnection> configure,
        RpcPeerOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(pipeName);
        ArgumentNullException.ThrowIfNull(sessionOptions);
        return StartCoreAsync(
            server,
            pipeName,
            configure,
            configurePeer => RpcMessagePackIpc.ListenNamedPipe(pipeName, configurePeer, options ?? PluginPeerOptions.CreateDefault()),
            sessionOptions);
    }

    /// <summary>
    /// Starts listening over any <paramref name="transport"/> (TCP, in-memory, …) — the transport-agnostic
    /// form, so a host is not locked to named pipes. Same per-connection lifecycle as the pipe overload;
    /// <see cref="PipeName"/> is empty. A <see langword="null"/> <paramref name="options"/> uses
    /// <see cref="PluginPeerOptions.CreateDefault"/>, the same bounded plugin profile as the pipe overload. Non-null
    /// <paramref name="options"/> replace that profile entirely; nothing is merged. To change only some limits,
    /// start from the profile: <c>new RpcPeerOptions(PluginPeerOptions.CreateDefault()) { ... }</c>.
    /// </summary>
    public static Task<PluginConnectionHost<TConnection>> StartAsync(
        PluginServer server,
        IServerTransport transport,
        Func<RpcPeer, PluginSession, TConnection> configure,
        RpcPeerOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(transport);
        return StartCoreAsync(
            server,
            pipeName: string.Empty,
            configure,
            configurePeer => RpcMessagePackIpc.Listen(transport, configurePeer, options ?? PluginPeerOptions.CreateDefault()),
            sessionOptions: null);
    }

    /// <summary>
    /// Starts listening over <paramref name="transport"/> like
    /// <see cref="StartAsync(PluginServer, IServerTransport, Func{RpcPeer, PluginSession, TConnection}, RpcPeerOptions?)"/>,
    /// but mints the peer's session with <paramref name="sessionOptions"/> instead of the server's defaults: for example
    /// to give this plugin its own <see cref="PluginSessionOptions.KernelIdNamespace"/>.
    /// </summary>
    public static Task<PluginConnectionHost<TConnection>> StartAsync(
        PluginServer server,
        IServerTransport transport,
        PluginSessionOptions sessionOptions,
        Func<RpcPeer, PluginSession, TConnection> configure,
        RpcPeerOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(transport);
        ArgumentNullException.ThrowIfNull(sessionOptions);
        return StartCoreAsync(
            server,
            pipeName: string.Empty,
            configure,
            configurePeer => RpcMessagePackIpc.Listen(transport, configurePeer, options ?? PluginPeerOptions.CreateDefault()),
            sessionOptions);
    }

    private static async Task<PluginConnectionHost<TConnection>> StartCoreAsync(
        PluginServer server,
        string pipeName,
        Func<RpcPeer, PluginSession, TConnection> configure,
        Func<Action<RpcPeer>, RpcHost> listen,
        PluginSessionOptions? sessionOptions)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentNullException.ThrowIfNull(configure);

        using (sessionOptions is null ? server.CreateSession() : server.CreateSession(sessionOptions))
        {
            // Validate the server before starting transport; the real per-peer session is still minted on accept.
        }

        var self = new PluginConnectionHost<TConnection>(pipeName, server, configure, sessionOptions);
        self._host = listen(self.ConfigurePeer);
        try
        {
            await self._host.StartAsync().ConfigureAwait(false);
        }
        catch (Exception startEx)
        {
            try
            {
                await self.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception disposeEx)
            {
                startEx.Data["PluginConnectionHost.StartCleanupException"] = disposeEx;
            }

            throw;
        }

        return self;
    }

    private void ConfigurePeer(RpcPeer peer)
    {
        // Single-connection contract: service only the FIRST peer. The transport may accept more (a named
        // pipe allows multiple instances by default), so actively close later peers instead of leaving a
        // live, un-provisioned connection parked in the host.
        if (Interlocked.Exchange(ref _accepted, 1) != 0)
        {
            _ = peer.DisposeAsync();
            return;
        }

        // Everything from minting the session onward runs inside the try. The caller provides its services
        // over the session (before the peer starts) and returns whatever it wants to await on Connected. If
        // CreateSession, the Disconnected wiring, or configure throws, dispose the just-minted session and
        // surface the failure on Connected/Disconnected instead of stranding both awaiters (and burning the
        // accept-once latch) on a half-provisioned peer.
        var server = Interlocked.Exchange(ref _server, null)!;
        var configure = Interlocked.Exchange(ref _configure, null)!;
        try
        {
            var sessionOptions = Interlocked.Exchange(ref _sessionOptions, null);
            var session = sessionOptions is null ? server.CreateSession() : server.CreateSession(sessionOptions);
            _session = session;
            peer.Disconnected += (_, _) =>
            {
                DisposeSessionOnce();        // revoke + unregister the kernels this peer owned
                _disconnected.TrySetResult();
            };

            var connection = configure(peer, session);
            if (connection is null)
            {
                throw new InvalidOperationException("The configure callback returned null.");
            }

            _connected.TrySetResult(connection);
        }
        catch (Exception ex)
        {
            DisposeSessionOnce();
            _connected.TrySetException(ex);
            _disconnected.TrySetException(ex);
            throw;
        }
    }

    private void DisposeSessionOnce()
    {
        if (Interlocked.Exchange(ref _sessionDisposed, 1) == 0)
        {
            Interlocked.Exchange(ref _session, null)?.Dispose();
        }
    }

    /// <summary>
    /// Completes the lifecycle awaiters on a local stop/dispose so a caller awaiting <see cref="Connected"/> or
    /// <see cref="Disconnected"/> can never hang. A local stop cancels the listener's read loop, so the peer's
    /// <c>Disconnected</c> event never fires — without this, both tasks would stay pending forever. A plugin that
    /// already connected wins the Connected race; one that never connected sees a cancellation; Disconnected
    /// always completes once the session has been torn down. <c>TrySet*</c> is idempotent, so a genuine peer-drop
    /// that already completed these is unaffected.
    /// </summary>
    private void CompleteLifecycle()
    {
        // Shutdown has drained configuration; a stopped single-connection host cannot use these again.
        Interlocked.Exchange(ref _server, null);
        Interlocked.Exchange(ref _configure, null);
        _connected.TrySetCanceled();
        _disconnected.TrySetResult();
    }

    /// <summary>
    /// Stops accepting connections and disposes the connected plugin's session. A local stop does not raise the
    /// peer's <c>Disconnected</c> event, so this is the cleanup path when the host shuts the listener down while
    /// a plugin is still connected; it also completes <see cref="Connected"/>/<see cref="Disconnected"/> so no
    /// awaiter is left hanging.
    /// </summary>
    public async Task StopAsync()
    {
        try
        {
            await _host.StopAsync().ConfigureAwait(false);
        }
        finally
        {
            DisposeSessionOnce();
            CompleteLifecycle();
        }
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        try
        {
            await _host.DisposeAsync().ConfigureAwait(false);
        }
        finally
        {
            DisposeSessionOnce();
            CompleteLifecycle();
        }
    }
}
