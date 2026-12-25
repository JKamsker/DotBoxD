using DotBoxD.Services.Diagnostics;

namespace DotBoxD.Services.Server;

public sealed partial class RpcHost
{
    public async Task StartAsync(CancellationToken ct = default)
    {
        var cts = BeginStart(ct);
        try
        {
            await _listener.StartAsync(cts.Token).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            HandleStartFailure(cts, ex);
            throw;
        }

        var onListenerStarted = _onListenerStartedForTest;
        if (onListenerStarted is not null)
        {
            await onListenerStarted().ConfigureAwait(false);
        }

        var recovery = CompleteStart(cts);
        if (recovery is null)
        {
            return;
        }

        await RecoverStartedListenerAsync(recovery.Value).ConfigureAwait(false);
    }

    private CancellationTokenSource BeginStart(CancellationToken ct)
    {
        lock (_lifecycleLock)
        {
            if (Volatile.Read(ref _disposed) != 0)
            {
                throw new ObjectDisposedException(nameof(RpcHost));
            }

            if (_cts is not null || _starting)
            {
                throw new InvalidOperationException("Host is already running.");
            }

            ct.ThrowIfCancellationRequested();

            var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            _cts = cts;
            _starting = true;
            _listenerStopped = 0;
            return cts;
        }
    }

    private void HandleStartFailure(CancellationTokenSource cts, Exception ex)
    {
        bool disposed;
        lock (_lifecycleLock)
        {
            disposed = Volatile.Read(ref _disposed) != 0;
            if (ReferenceEquals(_cts, cts) && _stopTask is null)
            {
                _cts = null;
                cts.Dispose();
            }

            _starting = false;
        }

        if (disposed && ex is OperationCanceledException)
        {
            throw new ObjectDisposedException(nameof(RpcHost));
        }
    }

    private StartRecovery? CompleteStart(CancellationTokenSource cts)
    {
        lock (_lifecycleLock)
        {
            if (Volatile.Read(ref _disposed) != 0)
            {
                var ownsCts = ReferenceEquals(_cts, cts);
                var disposeCts = ownsCts && _stopTask is null;
                if (ownsCts)
                {
                    _cts = null;
                    _stopTask = null;
                }

                return new StartRecovery(
                    Cts: cts,
                    DisposeCts: disposeCts,
                    Failure: new ObjectDisposedException(nameof(RpcHost)));
            }

            if (!ReferenceEquals(_cts, cts) || _stopTask is not null)
            {
                return new StartRecovery(Cts: cts, DisposeCts: false, Failure: null);
            }

            if (cts.IsCancellationRequested)
            {
                _cts = null;
                return new StartRecovery(
                    Cts: cts,
                    DisposeCts: true,
                    Failure: new InvalidOperationException("Host start was stopped before it completed."));
            }

            _starting = false;
            _acceptTask = _acceptLoop.RunAsync(cts.Token);
            return null;
        }
    }

    private async Task RecoverStartedListenerAsync(StartRecovery recovery)
    {
        try
        {
            if (Interlocked.Exchange(ref _listenerStopped, 1) == 0)
            {
                await _listener.StopAsync(CancellationToken.None).ConfigureAwait(false);
            }
        }
        catch (Exception stopEx)
        {
            RpcDiagnostics.Report("Listener stop during start recovery failed", stopEx);
        }
        finally
        {
            lock (_lifecycleLock)
            {
                _starting = false;
            }

            if (recovery.DisposeCts)
            {
                recovery.Cts.Dispose();
            }
        }

        if (recovery.Failure is not null)
        {
            throw recovery.Failure;
        }

        throw new InvalidOperationException("Host start was stopped before it completed.");
    }
    public Task StopAsync(CancellationToken ct = default)
    {
        TaskCompletionSource<bool> published;
        Task stopTask;
        lock (_lifecycleLock)
        {
            if (_cts is null)
            {
                return Task.CompletedTask;
            }

            if (_stopTask is not null)
            {
                // The running stop awaits the listener, so a listener that joined it would deadlock.
                return _listenerContext.IsStoppingListener ? Task.CompletedTask : _stopTask;
            }

            published = new TaskCompletionSource<bool>();
            stopTask = StopCoreAsync(_cts, _acceptTask, published.Task, ct);
            _stopTask = stopTask;
        }

        published.SetResult(true);
        return stopTask;
    }
    private async Task StopCoreAsync(
        CancellationTokenSource cts,
        Task? acceptTask,
        Task published,
        CancellationToken ct)
    {
        // Every later await can complete synchronously. Waiting here until _stopTask is assigned and the
        // lifecycle lock is released lets CompleteStop clear it, and keeps the listener out of the lock.
        await published.ConfigureAwait(false);
        var completed = false;
        Task? cancellation = null;
        var stopListenerBeforeCancel = acceptTask is not null && ct.IsCancellationRequested;
        try
        {
            if (stopListenerBeforeCancel)
            {
                await Task.Yield();
                await StopListenerOnceAsync(CancellationToken.None).ConfigureAwait(false);
            }
            cancellation = RpcHostCancellation.TryCancelAsync(cts);
            await RpcHostCancellation.WaitForCancellationRequestAsync(cts, cancellation).ConfigureAwait(false);
            if (!stopListenerBeforeCancel)
            {
                // Unblock Accept before joining it; cancellation callbacks can synchronously join Stop.
                await StopListenerOnceAsync(ct).ConfigureAwait(false);
            }
            if (acceptTask is not null)
            {
                await ObserveAcceptShutdownAsync(acceptTask).ConfigureAwait(false);
            }
            await _acceptLoop.DrainInFlightAsync().ConfigureAwait(false);
            await _peers.CloseAllAsync().ConfigureAwait(false);
            await _peers.AwaitCleanupAsync().ConfigureAwait(false);
            completed = true;
        }
        finally
        {
            if (cancellation is not null)
            {
                RpcHostCancellation.DisposeAfterCancellation(cts, cancellation);
            }
            CompleteStop(cts, completed);
        }
    }
    private static async Task ObserveAcceptShutdownAsync(Task acceptTask)
    {
        try
        {
            await acceptTask.ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            RpcDiagnostics.Report("Accept loop fault during shutdown", ex);
        }
    }

    private async Task StopListenerOnceAsync(CancellationToken ct)
    {
        if (Interlocked.Exchange(ref _listenerStopped, 1) != 0)
        {
            return;
        }

        try
        {
            await _listenerContext.StopListenerAsync(_listener, ct).ConfigureAwait(false);
        }
        catch
        {
            Volatile.Write(ref _listenerStopped, 0);
            throw;
        }
    }

    private void CompleteStop(CancellationTokenSource cts, bool completed)
    {
        lock (_lifecycleLock)
        {
            if (!ReferenceEquals(_cts, cts))
            {
                return;
            }

            _stopTask = null;
            if (completed)
            {
                _cts = null;
                _acceptTask = null;
            }
        }
    }
    public ValueTask DisposeAsync()
    {
        Task disposeTask;
        TaskCompletionSource<bool>? disposalCompletion = null;
        lock (_lifecycleLock)
        {
            if (_disposeTask is null)
            {
                Volatile.Write(ref _disposed, 1);
                disposalCompletion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                _disposeTask = disposalCompletion.Task;
            }

            disposeTask = _disposeTask;
        }

        if (_listenerContext.IsDisposingListener && !disposeTask.IsCompleted)
        {
            return default;
        }

        if (disposalCompletion is not null)
        {
            _ = CompleteDisposeAsync(disposalCompletion);
        }

        return new ValueTask(disposeTask);
    }

    private async Task CompleteDisposeAsync(TaskCompletionSource<bool> disposalCompletion)
    {
        try
        {
            await DisposeCoreAsync().ConfigureAwait(false);
            disposalCompletion.TrySetResult(true);
        }
        catch (Exception ex)
        {
            disposalCompletion.TrySetException(ex);
        }
    }

    private async Task DisposeCoreAsync()
    {
        await RpcHostDisposeCoordinator.DisposeAsync(
            () => StopAsync(),
            _peers.CloseAllAsync,
            _peers.AwaitCleanupAsync,
            () => _listenerContext.DisposeListenerAsync(_listener)).ConfigureAwait(false);
    }

    private readonly record struct StartRecovery(CancellationTokenSource Cts, bool DisposeCts, Exception? Failure);
}
