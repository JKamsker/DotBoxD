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

            // Waiting requests go on to run their kernel. Each must do that on a thread of its own, not one after the
            // other on the thread that finished the preparation.
            var completion = new TaskCompletionSource<ExecutionPlan>(TaskCreationOptions.RunContinuationsAsynchronously);
            running = completion.Task;
            _running.Add(key, running);

            // On its own thread: callers that block while they wait may hold every thread of the pool.
            _ = Task.Factory.StartNew(
                () => PrepareAndKeepAsync(host, source, key, completion),
                CancellationToken.None,
                TaskCreationOptions.LongRunning,
                TaskScheduler.Default);

            // Nobody may be waiting any more when it fails.
            _ = running.ContinueWith(
                static failed => _ = failed.Exception,
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
            return running;
        }
    }

    private async Task PrepareAndKeepAsync(
        SandboxHost host,
        ExecutionPlan source,
        WorkerPreparedPlanCache.CacheKey key,
        TaskCompletionSource<ExecutionPlan> completion)
    {
        try
        {
            var plan = await host.PrepareAsync(source.Module, source.Policy, _closed.Token).ConfigureAwait(false);
            prepared.TryAdd(source, plan);
            Remove(key);
            completion.SetResult(plan);
        }
        catch (OperationCanceledException ex) when (_closed.IsCancellationRequested)
        {
            Remove(key);
            completion.SetException(
                new ObjectDisposedException("The worker client was disposed while it prepared a plan.", ex));
        }
        catch (Exception ex)
        {
            Remove(key);
            completion.SetException(ex);
        }
    }

    // Before the result is published: a request that comes after a failure must start again, not get the same failure.
    private void Remove(WorkerPreparedPlanCache.CacheKey key)
    {
        lock (_gate)
        {
            _running.Remove(key);
        }
    }
}
