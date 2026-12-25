using DotBoxD.Hosting.Execution;

namespace DotBoxD.Hosting;

/// <summary>
/// Prepares each plan once, however many requests ask for it at the same time. A request stops waiting when its token
/// is cancelled, which also happens when the plan's wall time ends, but the preparation goes on and its result is kept.
/// Otherwise a plan that takes longer to prepare than its wall time would start over and time out on every request.
/// Preparation has size limits of its own, so work that nobody waits for any more still ends. Closing stops it.
/// </summary>
internal sealed class WorkerPlanPreparations(WorkerPreparedPlanCache prepared)
{
    private readonly object _gate = new();
    private readonly Dictionary<WorkerPreparedPlanCache.CacheKey, Task<ExecutionPlan>> _running = new();
    private readonly CancellationTokenSource _closed = new();

    public Task<ExecutionPlan> PrepareAsync(SandboxHost host, ExecutionPlan source, CancellationToken cancellationToken)
        => Running(host, source).WaitAsync(cancellationToken);

    /// <summary>Stops what is still being prepared; requests that wait for it see the client as disposed.</summary>
    public void Close() => _closed.Cancel();

    private Task<ExecutionPlan> Running(SandboxHost host, ExecutionPlan source)
    {
        var key = WorkerPreparedPlanCache.CacheKey.Create(source);
        lock (_gate)
        {
            if (_running.TryGetValue(key, out var running))
            {
                return running;
            }

            // It may have finished since the caller looked: results are stored before they leave the running set.
            if (prepared.TryGet(source, out var plan))
            {
                return Task.FromResult(plan);
            }

            running = Task.Run(() => PrepareAndKeepAsync(host, source, key), CancellationToken.None);
            _running.Add(key, running);

            // Nobody may be waiting any more when it fails.
            _ = running.ContinueWith(
                static failed => _ = failed.Exception,
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
            return running;
        }
    }

    private async Task<ExecutionPlan> PrepareAndKeepAsync(
        SandboxHost host,
        ExecutionPlan source,
        WorkerPreparedPlanCache.CacheKey key)
    {
        try
        {
            var plan = await host.PrepareAsync(source.Module, source.Policy, _closed.Token).ConfigureAwait(false);
            prepared.TryAdd(source, plan);
            return plan;
        }
        catch (OperationCanceledException ex) when (_closed.IsCancellationRequested)
        {
            throw new ObjectDisposedException("The worker client was disposed while it prepared a plan.", ex);
        }
        finally
        {
            // Waits for the lock that adds the task, so this cannot run first.
            lock (_gate)
            {
                _running.Remove(key);
            }
        }
    }
}
