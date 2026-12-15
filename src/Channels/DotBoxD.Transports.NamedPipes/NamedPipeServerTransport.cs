using System.IO.Pipes;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using DotBoxD.Services.Protocol;
using DotBoxD.Services.Transport;
namespace DotBoxD.Transports.NamedPipes;
/// <summary>
/// Server transport for accepting DotBoxD connections over a named pipe.
/// The message size limit must be between <see cref="MessageFramer.HeaderSize"/> and
/// <see cref="MessageFramer.MaxMessageSize"/> bytes, inclusive.
/// </summary>
public sealed class NamedPipeServerTransport : IServerTransport
{
    /// <summary>
    /// Default idle timeout applied to accepted connections' frame reads
    /// (30 seconds). Mirrors <c>TcpConnection.DefaultFrameReadIdleTimeout</c> so accepted pipe
    /// connections get the same finite slow-loris defense the TCP transport applies by default.
    /// </summary>
    public static readonly TimeSpan DefaultFrameReadIdleTimeout = TimeSpan.FromSeconds(30);
    private readonly object _sync = new();
    private readonly string _pipeName;
    private readonly int _maxAllowedServerInstances;
    private readonly int _maxMessageSize;
    private CancellationTokenSource? _stopCts;
    private NamedPipeServerStream? _pendingStream;
    private Task? _disposeTask;
    private int _started;
    private int _disposed;
    private int _connectionAccepted;
    public NamedPipeServerTransport(
        string pipeName,
        int maxAllowedServerInstances = NamedPipeServerStream.MaxAllowedServerInstances,
        int maxMessageSize = MessageFramer.MaxMessageSize)
    {
        _pipeName = NamedPipeServerTransportValidation.ValidatePipeName(pipeName);
        _maxAllowedServerInstances = NamedPipeServerTransportValidation.ValidateMaxAllowedServerInstances(
            maxAllowedServerInstances,
            nameof(maxAllowedServerInstances));
        _maxMessageSize = NamedPipeServerTransportValidation.ValidateMaxMessageSize(
            maxMessageSize,
            nameof(maxMessageSize));
    }
    /// <summary>
    /// Idle timeout applied to accepted connections' frame reads (slow-loris
    /// defense). <see langword="null"/> uses <see cref="DefaultFrameReadIdleTimeout"/>;
    /// <see cref="Timeout.InfiniteTimeSpan"/> disables it. See <see cref="StreamConnection"/>.
    /// </summary>
    public TimeSpan? FrameReadIdleTimeout { get; init; }
    public Task StartAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        // Validate and publish under the same lock as stop/disposal so a delayed start cannot revive
        // a disposed server or replace a cancellation source still owned by an in-flight stop.
        lock (_sync)
        {
            ThrowIfDisposed();
            if (Volatile.Read(ref _started) != 0)
            {
                throw new InvalidOperationException("Server already started.");
            }
            _stopCts = new CancellationTokenSource();
            Volatile.Write(ref _started, 1);
        }
        // Test seam (null/no-op in production): fires after the atomic publish so a test can race
        // StopAsync against a fully-initialized transport. Never set in production.
        var transitionHook = _onStartTransitionForTest;
        if (transitionHook is not null)
        {
            return transitionHook();
        }
        return Task.CompletedTask;
    }
    /// <summary>Test-only seam: invoked after <see cref="StartAsync"/> publishes its state and releases
    /// the lifecycle lock. Never set in production.</summary>
    internal Func<Task>? _onStartTransitionForTest;
    /// <summary>Test accessor: current started flag.</summary>
    internal int StartedForTest => Volatile.Read(ref _started);
    /// <summary>Test accessor: current stop source (read under the lock for a consistent view).</summary>
    internal CancellationTokenSource? StopCtsForTest
    {
        get { lock (_sync) { return _stopCts; } }
    }
    public async Task<IRpcChannel> AcceptAsync(CancellationToken ct = default)
    {
        ThrowIfDisposed();
        ct.ThrowIfCancellationRequested();
        NamedPipeServerStream? stream = null;
        CancellationTokenSource linkedCts;
        try
        {
            // Take _sync to register the pending stream AND build the stop-linked token together, so a
            // concurrent StopAsync — which nulls and disposes _stopCts under the same lock — cannot slip
            // between the started/stop-source check and the _stopCts.Token read (which would otherwise
            // throw NullReference/ObjectDisposed instead of cancelling cleanly). Create the
            // instance here too, so a rejected second accept never trips the first-instance check.
            lock (_sync)
            {
                if (Volatile.Read(ref _started) == 0 || _stopCts is null)
                {
                    throw new InvalidOperationException("Server not started.");
                }
                if (_pendingStream is not null)
                {
                    throw new InvalidOperationException("Only one pending named-pipe accept is supported per transport.");
                }
                stream = CreateStream();
                _pendingStream = stream;
                linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct, _stopCts.Token);
            }
        }
        catch
        {
            if (stream is not null)
            {
                ClearPendingStream(stream);
                stream.Dispose();
            }
            throw;
        }
        try
        {
            using (linkedCts)
            {
                await WaitForConnectionAsync(stream, linkedCts.Token).ConfigureAwait(false);
                // Test seam (null/no-op in production): lets a test deterministically interleave StopAsync
                // (which disposes _pendingStream) between WaitForConnectionAsync returning and the
                // StreamConnection construction below. Never set in production.
                var connectedHook = _onConnectionEstablishedForTest;
                if (connectedHook is not null)
                {
                    await connectedHook().ConfigureAwait(false);
                }
                // Re-check after the wait (and the test seam) returns: a StopAsync that raced in here
                // disposed _pendingStream and cancelled the linked token, so constructing a channel now
                // would hand back a connection over an already-disposed pipe. Surface the stop as
                // cancellation instead.
                if (linkedCts.IsCancellationRequested || !stream.IsConnected)
                {
                    throw new OperationCanceledException(linkedCts.Token);
                }
                Volatile.Write(ref _connectionAccepted, 1);
                return new StreamConnection(
                    stream,
                    $"pipe://./{_pipeName}",
                    ownsStream: true,
                    _maxMessageSize,
                    FrameReadIdleTimeout ?? DefaultFrameReadIdleTimeout);
            }
        }
        catch
        {
            stream.Dispose();
            throw;
        }
        finally
        {
            ClearPendingStream(stream);
        }
    }
    /// <summary>
    /// Test-only seam invoked once after <c>WaitForConnectionAsync</c> returns and before the
    /// <see cref="StreamConnection"/> is constructed, so a test can deterministically interleave
    /// <see cref="StopAsync"/> (which disposes the pending stream) there. Never set in production.
    /// </summary>
    internal Func<Task>? _onConnectionEstablishedForTest;
    public Task StopAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        // Mark stopped and detach its source atomically with respect to StartAsync.
        CancellationTokenSource? stopCts;
        lock (_sync)
        {
            if (Interlocked.Exchange(ref _started, 0) == 0)
            {
                return Task.CompletedTask;
            }
            stopCts = _stopCts;
            _stopCts = null;
            // Cancel BEFORE disposing the pending stream. Disposing the stream wakes a blocked
            // WaitForConnectionAsync with ObjectDisposedException, IOException, or SocketException
            // depending on platform/runtime, and its catch filters convert that to OperationCanceledException
            // only when the (linked) token is already cancelled. The linked token derives from _stopCts,
            // so cancelling first closes the dispose-before-cancel window: a stopped pending accept always
            // surfaces as cancellation, never a raw disposal/socket exception.
            stopCts?.Cancel();
            _pendingStream?.Dispose();
            _pendingStream = null;
        }
        // Test seam: fires outside _sync so a blocked AcceptAsync can run its finally and complete.
        var afterStopHook = _beforeStopCancelForTest;
        if (afterStopHook is not null)
        {
            return CompleteStopAsync(afterStopHook, stopCts);
        }
        stopCts?.Dispose();
        return Task.CompletedTask;
    }
    /// <summary>
    /// Test-only seam invoked inside <see cref="StopAsync"/> after the stop source has been cancelled and
    /// the pending stream disposed (outside <c>_sync</c>). Lets a test park until a woken <c>AcceptAsync</c>
    /// has fully unwound, to assert it surfaced cancellation. Never set in production.
    /// </summary>
    internal Func<Task>? _beforeStopCancelForTest;
    private static async Task CompleteStopAsync(Func<Task> hook, CancellationTokenSource? stopCts)
    {
        await hook().ConfigureAwait(false);
        stopCts?.Dispose();
    }
    public ValueTask DisposeAsync()
    {
        TaskCompletionSource<bool> disposeCompletion;
        lock (_sync)
        {
            if (_disposeTask is not null)
            {
                return new ValueTask(_disposeTask);
            }

            Volatile.Write(ref _disposed, 1);
            disposeCompletion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _disposeTask = disposeCompletion.Task;
        }

        _ = CompleteDisposeAsync(disposeCompletion);
        return new ValueTask(disposeCompletion.Task);
    }

    private async Task CompleteDisposeAsync(TaskCompletionSource<bool> disposeCompletion)
    {
        try
        {
            await StopAsync().ConfigureAwait(false);
            disposeCompletion.TrySetResult(true);
        }
        catch (Exception ex)
        {
            disposeCompletion.TrySetException(ex);
        }
    }
    // Until a connection is handed out, the instance must be the name's first (fails if another
    // process squats it). Later instances coexist with connected ones. Windows on .NET 5+ only.
    private NamedPipeServerStream CreateStream() =>
        new(
            _pipeName,
            PipeDirection.InOut,
            _maxAllowedServerInstances,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly |
                (Volatile.Read(ref _connectionAccepted) == 0 ? FirstPipeInstance : PipeOptions.None));
    // PipeOptions.FirstPipeInstance (FILE_FLAG_FIRST_PIPE_INSTANCE) is not part of netstandard2.1.
    private static readonly PipeOptions FirstPipeInstance =
        RuntimeInformation.IsOSPlatform(OSPlatform.Windows) && Enum.IsDefined(typeof(PipeOptions), 0x00080000)
            ? (PipeOptions)0x00080000
            : PipeOptions.None;
    private void ClearPendingStream(NamedPipeServerStream stream)
    {
        lock (_sync)
        {
            if (ReferenceEquals(_pendingStream, stream))
            {
                _pendingStream = null;
            }
        }
    }
    private void ThrowIfDisposed()
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            throw new ObjectDisposedException(nameof(NamedPipeServerTransport));
        }
    }
    private static async Task WaitForConnectionAsync(NamedPipeServerStream stream, CancellationToken ct)
    {
        try
        {
            using (ct.Register(static state => ((NamedPipeServerStream)state!).Dispose(), stream))
            {
                await stream.WaitForConnectionAsync().ConfigureAwait(false);
            }
        }
        catch (ObjectDisposedException) when (ct.IsCancellationRequested)
        {
            throw new OperationCanceledException(ct);
        }
        catch (IOException) when (ct.IsCancellationRequested)
        {
            throw new OperationCanceledException(ct);
        }
        catch (SocketException) when (ct.IsCancellationRequested)
        {
            throw new OperationCanceledException(ct);
        }
        catch (NullReferenceException) when (ct.IsCancellationRequested)
        {
            throw new OperationCanceledException(ct);
        }
    }

}
