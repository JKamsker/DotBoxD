using DotBoxD.Hosting.Execution;

namespace DotBoxD.Hosting;

/// <summary>
/// Prepares each plan once, however many requests ask for it at the same time. A request stops waiting when its token
/// is cancelled, which also happens when the plan's wall time ends, but the preparation goes on and its result is kept.
/// Otherwise a plan that takes longer to prepare than its wall time would start over and time out on every request.
/// Preparation has size limits of its own, so work that nobody waits for any more still ends. Closing stops it.
/// Only so many plans are prepared at once: a request for one more waits first, so requests that give up cannot leave
/// ever more work behind.
/// </summary>
internal sealed class WorkerPlanPreparations(
    WorkerPreparedPlanCache prepared,
    int maxRunning = WorkerPlanPreparations.MaxRunning,
    Action? beforeCapacityAdmission = null)
{
    private const int MaxRunning = 32;

    private readonly object _gate = new();
    private readonly Dictionary<WorkerPreparedPlanCache.CacheKey, Task<ExecutionPlan>> _running = new();
    private readonly CancellationTokenSource _closed = new();
    private TaskCompletionSource _ended = NewSignal();

    public async Task<ExecutionPlan> PrepareAsync(
        SandboxHost host,
        ExecutionPlan source,
        CancellationToken cancellationToken)
    {
        while (true)
        {
            if (Running(host, source, out var ended) is { } running)
            {
                return await running.WaitAsync(cancellationToken).ConfigureAwait(false);
            }

            await ended.WaitAsync(cancellationToken).ConfigureAwait(false);
            beforeCapacityAdmission?.Invoke();
            // The capacity signal and cancellation can race. Do not re-enter admission after the request has
            // stopped waiting, or a canceled request could start preparation work nobody will observe.
            cancellationToken.ThrowIfCancellationRequested();
        }
    }

    /// <summary>Stops what is still being prepared; requests that wait for it see the client as disposed.</summary>
    public void Close() => _closed.Cancel();

    internal Task WaitForIdleAsync()
    {
        lock (_gate)
        {
            return _running.Count == 0 ? Task.CompletedTask : Task.WhenAll(_running.Values);
        }
    }

    // Null when too many are running. The other task then completes as soon as one of them has ended.
    private Task<ExecutionPlan>? Running(SandboxHost host, ExecutionPlan source, out Task ended)
    {
        var key = WorkerPreparedPlanCache.CacheKey.Create(source);
        lock (_gate)
        {
            ended = _ended.Task;
            if (_running.TryGetValue(key, out var running))
            {
                return running;
            }

            // It may have finished since the caller looked: results are stored before they leave the running set.
            if (prepared.TryGet(source, out var plan))
            {
                return Task.FromResult(plan);
            }

            if (_running.Count >= maxRunning)
            {
                return null;
            }

            // Waiting requests go on to run their kernel. Each must do that on a thread of its own, not one after the
            // other on the thread that finished the preparation.
            var completion = new TaskCompletionSource<ExecutionPlan>(TaskCreationOptions.RunContinuationsAsynchronously);
            running = completion.Task;
            _running.Add(key, running);
            _ = Task.Run(() => PrepareAndKeepAsync(host, source, key, completion), CancellationToken.None);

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
            _ended.SetResult();
            _ended = NewSignal();
        }
    }

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
}
