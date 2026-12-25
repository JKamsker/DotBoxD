namespace DotBoxD.Isolation;

/// <summary>Starts and supervises workers using a required isolation backend.</summary>
public sealed class WorkerSupervisor
{
    /// <summary><see cref="Exception.Data"/> key of a cleanup failure that followed a startup failure.</summary>
    internal const string CleanupFailureKey = "DotBoxD.Isolation.CleanupFailure";

    private readonly IWorkerIsolationBackend _backend;
    private readonly string[] _deniedPaths;
    private readonly object _gate = new();
    private readonly Dictionary<string, WorkerProcess> _workers = new(StringComparer.Ordinal);

    public WorkerSupervisor()
        : this(WorkerIsolationBackendFactory.CreateDefault())
    {
    }

    public WorkerSupervisor(IWorkerIsolationBackend backend)
        : this(backend, new WorkerSupervisorOptions())
    {
    }

    public WorkerSupervisor(IWorkerIsolationBackend backend, WorkerSupervisorOptions options)
    {
        _backend = backend ?? throw new ArgumentNullException(nameof(backend));
        ArgumentNullException.ThrowIfNull(options);
        _deniedPaths = [.. options.DeniedPaths];
    }

    public async ValueTask<WorkerProcess> StartAsync(
        WorkerLaunchRequest request,
        IsolationProfile profile,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(profile);
        if (!_backend.IsSupported(profile))
        {
            throw new WorkerIsolationUnavailableException($"Isolation profile '{profile.Name}' is unsupported.");
        }

        WorkerPathPolicy.EnsureNotDenied(request, profile, _deniedPaths);
        ValidateSessionBinding(request, profile);
        using var startup = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken, request.Session?.RevocationToken ?? default);
        startup.CancelAfter(TimeSpan.FromSeconds(10));
        var process = await _backend.LaunchAsync(request, profile, startup.Token).ConfigureAwait(false);
        try
        {
            startup.Token.ThrowIfCancellationRequested();

            if (profile.RequireAuthenticatedIpc || request.Session is not null)
            {
                await process.AuthenticateAsync(
                    request.Authenticator!,
                    request.Session!,
                    cancellationToken: startup.Token).ConfigureAwait(false);
                startup.Token.ThrowIfCancellationRequested();
            }

            process.BindRevocation(request.Session?.RevocationToken ?? default);

            WorkerProcess? previous = null;
            lock (_gate)
            {
                // Replacing the previous worker is the commit point. A later cancellation keeps the new worker,
                // because the previous one cannot be restored; revocation still terminates it.
                startup.Token.ThrowIfCancellationRequested();
                if (_workers.TryGetValue(request.Identity.Id, out previous))
                {
                    previous.KillTree();
                    _workers.Remove(request.Identity.Id);
                }

                _workers.Add(request.Identity.Id, process);
            }

            _ = ObserveExitAsync(request.Identity.Id, process);

            if (previous is not null)
            {
                await previous.DisposeAsync().ConfigureAwait(false);
                request.Session?.RevocationToken.ThrowIfCancellationRequested();
            }
        }
        catch (Exception startupFailure)
        {
            RemoveIfCurrent(request.Identity.Id, process);
            try
            {
                await process.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception cleanupFailure) when (startupFailure is OperationCanceledException canceled)
            {
                throw new OperationCanceledException(canceled.Message, cleanupFailure, canceled.CancellationToken);
            }
            catch (Exception cleanupFailure)
            {
                // The startup failure stays primary; keep the cleanup failure for diagnosis.
                startupFailure.Data[CleanupFailureKey] = cleanupFailure;
            }

            throw;
        }

        return process;
    }

    /// <summary>Samples the current worker for a host-assigned plugin ID.</summary>
    public WorkerResourceUsage? GetUsage(string pluginId)
    {
        WorkerProcess? process;
        lock (_gate)
        {
            _workers.TryGetValue(pluginId, out process);
        }

        if (process is null)
        {
            return null;
        }

        try
        {
            if (!process.HasExited)
            {
                return process.GetUsage();
            }
        }
        catch (InvalidOperationException)
        {
            return null;
        }

        RemoveIfCurrent(pluginId, process);
        return null;
    }

    private void RemoveIfCurrent(string pluginId, WorkerProcess process)
    {
        lock (_gate)
        {
            if (_workers.TryGetValue(pluginId, out var current) && ReferenceEquals(current, process))
            {
                _workers.Remove(pluginId);
            }
        }
    }

    private async Task ObserveExitAsync(string pluginId, WorkerProcess process)
    {
        try
        {
            await process.WaitForExitAsync().ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // The lifetime deadline terminated the worker.
        }
        catch (InvalidOperationException)
        {
            // Disposal and exit can race while the supervisor is replacing a worker.
        }
        finally
        {
            RemoveIfCurrent(pluginId, process);
        }
    }

    public async ValueTask StopAsync(string pluginId)
    {
        WorkerProcess? process;
        lock (_gate)
        {
            _workers.Remove(pluginId, out process);
        }

        if (process is not null)
        {
            await process.DisposeAsync().ConfigureAwait(false);
        }
    }

    public async ValueTask StopAllAsync()
    {
        WorkerProcess[] processes;
        lock (_gate)
        {
            processes = _workers.Values.ToArray();
            _workers.Clear();
        }

        System.Runtime.ExceptionServices.ExceptionDispatchInfo? firstFailure = null;
        foreach (var process in processes)
        {
            try
            {
                await process.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                firstFailure ??= System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(exception);
            }
        }

        firstFailure?.Throw();
    }

    private static void ValidateSessionBinding(WorkerLaunchRequest request, IsolationProfile profile)
    {
        if (!profile.RequireAuthenticatedIpc && request.Session is null && request.Authenticator is null)
        {
            return;
        }

        if (request.Session is null || request.Authenticator is null)
        {
            throw new WorkerAuthenticationException("An authenticated worker session and authenticator are required.");
        }

        if (!string.Equals(request.Identity.Id, request.Session.Identity.Id, StringComparison.Ordinal) ||
            !string.Equals(request.Identity.Version, request.Session.Identity.Version, StringComparison.Ordinal))
        {
            throw new WorkerAuthenticationException("Worker identity does not match the authenticated session.");
        }

        request.Session.RevocationToken.ThrowIfCancellationRequested();
    }
}
