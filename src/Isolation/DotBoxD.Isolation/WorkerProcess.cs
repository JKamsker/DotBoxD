using System.Diagnostics;
using DotBoxD.Capabilities;

namespace DotBoxD.Isolation;

/// <summary>Live worker tree totals. Shared resident pages may be counted in multiple processes.</summary>
public sealed record WorkerResourceUsage(TimeSpan CpuTime, long ResidentBytes, int ProcessCount);

/// <summary>Owns a launched worker process and guarantees process-tree cleanup.</summary>
public sealed class WorkerProcess : IAsyncDisposable
{
    private static readonly TimeSpan DisposeExitTimeout = TimeSpan.FromSeconds(5);
    private readonly Process _process;
    private readonly CancellationTokenSource _deadline;
    private readonly CancellationTokenRegistration _timeoutRegistration;
    private CancellationTokenRegistration _revocationRegistration;
    private readonly Stream? _standardInput;
    private readonly Stream? _standardOutput;
    private readonly Stream? _standardError;
    private readonly IDisposable? _resources;
    private readonly Func<int>? _getExitCode;
    private readonly Action? _terminateTree;
    private readonly Action? _onExit;
    private int _disposed;
    private CapabilitySession? _authenticatedSession;
    private int _channelOpened;
    private int _authenticationStarted;

    private readonly Func<Process, WorkerResourceUsage?>? _measureUsage;

    // System.Diagnostics.Process is not safe for concurrent use, and one race matters here: it records "has exited"
    // one statement before it records the exit code, so a second thread asking in between reads exit code 0 for a
    // worker that was killed or failed. Every read of the process's state therefore happens under this gate, and
    // the exit code is read exactly once, by ObserveExitAsync. The Exited handler only sets a signal: it runs under
    // the Process's own lock, where taking the gate could deadlock against a thread that holds it.
    private readonly object _processGate = new();
    private readonly TaskCompletionSource _exitSignal = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Task<int> _exit;

    /// <summary>Transfers ownership of a started process with redirected standard streams to the supervisor.</summary>
    public WorkerProcess(Process process, TimeSpan maxLifetime, Func<Process, WorkerResourceUsage?>? measureUsage = null)
        : this(process, maxLifetime, measureUsage, null, null, null, null)
    {
    }

    internal WorkerProcess(
        Process process,
        TimeSpan maxLifetime,
        Func<Process, WorkerResourceUsage?>? measureUsage,
        Stream? standardInput,
        Stream? standardOutput,
        Stream? standardError,
        IDisposable? resources,
        Func<int>? getExitCode = null,
        Action? terminateTree = null,
        Action? onExit = null)
    {
        ArgumentNullException.ThrowIfNull(process);
        if (maxLifetime <= TimeSpan.Zero || maxLifetime.TotalMilliseconds > int.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(maxLifetime));
        _measureUsage = measureUsage;
        _standardInput = standardInput;
        _standardOutput = standardOutput;
        _standardError = standardError;
        _resources = resources;
        _getExitCode = getExitCode;
        _terminateTree = terminateTree;
        _onExit = onExit;
        _process = process;
        _exit = ObserveExitAsync();
        _process.Exited += (_, _) => _exitSignal.TrySetResult();
        try
        {
            _process.EnableRaisingEvents = true;
            if (_process.HasExited)
            {
                _exitSignal.TrySetResult();
            }
        }
        catch (InvalidOperationException)
        {
            // The process ended before events could be enabled.
            _exitSignal.TrySetResult();
        }
        _deadline = new CancellationTokenSource(maxLifetime);
        _timeoutRegistration = _deadline.Token.Register(static worker => ((WorkerProcess)worker!).KillTree(), this);
    }

    /// <summary>Returns a live snapshot, or null when the process tree is unavailable or changing.</summary>
    public WorkerResourceUsage? GetUsage()
    {
        if (Volatile.Read(ref _disposed) != 0 || _measureUsage is null)
        {
            return null;
        }

        lock (_processGate)
        {
            if (Volatile.Read(ref _disposed) != 0)
            {
                return null;
            }

            // Disposal can start during the measurement. It kills the tree, so the sample is stale.
            var usage = _measureUsage(_process);
            return Volatile.Read(ref _disposed) == 0 ? usage : null;
        }
    }

    public int ProcessId => _process.Id;

    public Stream StandardInput => _standardInput ?? _process.StandardInput.BaseStream;

    public Stream StandardOutput => _standardOutput ?? _process.StandardOutput.BaseStream;

    public Stream StandardError => _standardError ?? _process.StandardError.BaseStream;

    public bool HasExited
    {
        get
        {
            if (_exit.IsCompleted)
            {
                return true;
            }

            lock (_processGate)
            {
                return _process.HasExited;
            }
        }
    }

    public async ValueTask<int> WaitForExitAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _deadline.Token);
        try
        {
            return await _exit.WaitAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            KillTree();
            throw;
        }
    }

    private async Task<int> ObserveExitAsync()
    {
        await _exitSignal.Task.ConfigureAwait(false);
        _onExit?.Invoke();
        lock (_processGate)
        {
            return _getExitCode?.Invoke() ?? _process.ExitCode;
        }
    }

    public async ValueTask AuthenticateAsync(
        WorkerIpcAuthenticator authenticator,
        CapabilitySession session,
        int maxFrameBytes = WorkerIpcProtocol.DefaultMaxFrameBytes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(authenticator);
        ArgumentNullException.ThrowIfNull(session);
        ThrowIfDisposed();
        if (Interlocked.Exchange(ref _authenticationStarted, 1) != 0)
        {
            throw new WorkerAuthenticationException("Worker authentication has already started.");
        }
        var challenge = authenticator.CreateChallenge(session);
        // Synchronous pipe handles may keep an in-progress read blocked until the writer exits.
        using var stop = cancellationToken.Register(static state => ((WorkerProcess)state!).KillTree(), this);
        try
        {
            await WorkerIpcProtocol.WriteChallengeAsync(StandardInput, challenge, cancellationToken).ConfigureAwait(false);
            var proof = await WorkerIpcProtocol.ReadProofAsync(StandardOutput, maxFrameBytes, cancellationToken).ConfigureAwait(false);
            if (!authenticator.Verify(challenge, proof, session))
            {
                KillTree();
                throw new WorkerAuthenticationException("Worker authentication proof was rejected.");
            }

            session.RevocationToken.ThrowIfCancellationRequested();
            _authenticatedSession = session;
        }
        catch (WorkerAuthenticationException)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            KillTree();
            throw;
        }
        catch (Exception)
        {
            KillTree();
            cancellationToken.ThrowIfCancellationRequested();
            throw new WorkerAuthenticationException("Worker authentication exchange failed.");
        }
    }

    /// <summary>Claims this authenticated pipe pair once, for the exact session used during startup.</summary>
    public WorkerRpcChannel OpenRpcChannel(CapabilitySession session,
        int maxFrameBytes = WorkerIpcProtocol.DefaultMaxFrameBytes, int maxFramesPerSecond = 128)
    {
        ArgumentNullException.ThrowIfNull(session);
        ThrowIfDisposed();
        WorkerRpcChannel.ValidateLimits(maxFrameBytes, maxFramesPerSecond);
        if (!ReferenceEquals(_authenticatedSession, session) || session.RevocationToken.IsCancellationRequested ||
            Interlocked.Exchange(ref _channelOpened, 1) != 0)
        {
            throw new WorkerAuthenticationException("Worker channel is unavailable for this session.");
        }
        return new WorkerRpcChannel(StandardOutput, StandardInput, session, maxFrameBytes, maxFramesPerSecond);
    }

    internal void BindRevocation(CancellationToken revocationToken)
    {
        if (revocationToken.CanBeCanceled)
        {
            _revocationRegistration = revocationToken.Register(
                static state => ((WorkerProcess)state!).KillTree(),
                this);
        }
    }

    public void KillTree()
    {
        if (_terminateTree is not null)
        {
            _terminateTree();
            return;
        }

        try
        {
            // Kill does not disturb the exit state other threads read (it never updates it), so it needs no gate.
            if (!_exit.IsCompleted)
            {
                _process.Kill(entireProcessTree: true);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or AggregateException)
        {
            // The worker exited or was disposed concurrently.
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _revocationRegistration.Dispose();
        _timeoutRegistration.Dispose();
        _deadline.Dispose();
        try
        {
            KillTree();
            // A process stuck in uninterruptible kernel state must not hang host shutdown.
            await _exit.WaitAsync(DisposeExitTimeout).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is TimeoutException or OperationCanceledException or InvalidOperationException)
        {
            // Release the handles anyway. The kill was already delivered.
        }
        finally
        {
            lock (_processGate)
            {
                _process.Dispose();
            }

            // Nobody can learn the exit code of a worker that never exited; end any wait still pending on it.
            _exitSignal.TrySetCanceled();
            _ = _exit.ContinueWith(static task => _ = task.Exception, CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            _standardInput?.Dispose();
            _standardOutput?.Dispose();
            _standardError?.Dispose();
            _resources?.Dispose();
        }
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
    }
}

public sealed class WorkerAuthenticationException(string message)
    : Exception(message);
