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
        if (onExit is not null)
        {
            _process.Exited += (_, _) => onExit();
            _process.EnableRaisingEvents = true;
        }
        _deadline = new CancellationTokenSource(maxLifetime);
        _timeoutRegistration = _deadline.Token.Register(static worker => ((WorkerProcess)worker!).KillTree(), this);
    }

    /// <summary>Returns a live snapshot, or null when the process tree is unavailable or changing.</summary>
    public WorkerResourceUsage? GetUsage()
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return null;
        }

        var usage = _measureUsage?.Invoke(_process);
        return Volatile.Read(ref _disposed) == 0 ? usage : null;
    }

    public int ProcessId => _process.Id;

    public Stream StandardInput => _standardInput ?? _process.StandardInput.BaseStream;

    public Stream StandardOutput => _standardOutput ?? _process.StandardOutput.BaseStream;

    public Stream StandardError => _standardError ?? _process.StandardError.BaseStream;

    public bool HasExited => _process.HasExited;

    public async ValueTask<int> WaitForExitAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _deadline.Token);
        try
        {
            await _process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            _onExit?.Invoke();
            return _getExitCode?.Invoke() ?? _process.ExitCode;
        }
        catch (OperationCanceledException)
        {
            KillTree();
            throw;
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
            if (!_process.HasExited)
            {
                _process.Kill(entireProcessTree: true);
            }
        }
        catch (InvalidOperationException)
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
            using var exitWait = new CancellationTokenSource(DisposeExitTimeout);
            await _process.WaitForExitAsync(exitWait.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Release the handles anyway. The kill was already delivered.
        }
        finally
        {
            _process.Dispose();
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
