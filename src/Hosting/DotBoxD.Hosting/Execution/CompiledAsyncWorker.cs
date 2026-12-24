using System.Runtime.ExceptionServices;
using DotBoxD.Hosting.Execution.Compiled;
using DotBoxD.Kernels.Runtime;
using DotBoxD.Kernels.Sandbox;

namespace DotBoxD.Hosting.Execution;

internal sealed class CompiledAsyncWorker(
    Func<SandboxExecutionResult> execute,
    AsyncBindingCompletionHistory? history)
{
    private readonly TaskCompletionSource<SandboxExecutionResult> _completion =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    public static ValueTask<SandboxExecutionResult> RunAsync(Func<SandboxExecutionResult> execute)
        => RunAsync(execute, history: null);

    /// <summary>
    /// Runs <paramref name="execute"/> on a dedicated worker thread, or directly on the caller when
    /// <paramref name="history"/> shows the entrypoint's async bindings have been completing synchronously and the
    /// caller has no synchronization context or custom task scheduler a pending binding could need. A run that does
    /// meet a pending binding there blocks the caller until it completes (bounded by the run's wall-time budget and
    /// cancellation, as on the worker) and sends the entrypoint's following runs back to the worker.
    /// </summary>
    public static ValueTask<SandboxExecutionResult> RunAsync(
        Func<SandboxExecutionResult> execute,
        AsyncBindingCompletionHistory? history)
    {
        if (history is { PrefersInline: true } && CanRunOnCaller())
        {
            return ValueTask.FromResult(RunInline(execute, history));
        }

        var worker = new CompiledAsyncWorker(execute, history);
        worker.Start();
        return new ValueTask<SandboxExecutionResult>(worker._completion.Task);
    }

    public static SandboxExecutionResult RunInline(Func<SandboxExecutionResult> execute)
        => RunInline(execute, history: null);

    private static bool CanRunOnCaller()
        => SynchronizationContext.Current is null && TaskScheduler.Current == TaskScheduler.Default;

    private static SandboxExecutionResult RunInline(
        Func<SandboxExecutionResult> execute,
        AsyncBindingCompletionHistory? history)
    {
        using var pump = new CompiledAwaitPump();
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(pump);
        using var scope = CompiledBindingDispatcher.EnterAwaitPump(pump);
        try
        {
            return execute();
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
            history?.Record(pump.Waited);
        }
    }

    public static SandboxExecutionResult RunInline(
        CompiledExecutable executable,
        ExecutionPlan plan,
        string entrypoint,
        SandboxValue input,
        SandboxExecutionOptions options,
        CancellationToken cancellationToken)
        => RunInline(() => CompiledExecutionRunner.ExecuteCore(
            executable, plan, entrypoint, input, options, cancellationToken));

    private void Start() => CompiledWorkerThreads.Run(Run);

    private void Run()
    {
        try
        {
            _completion.SetResult(RunInline(execute, history));
        }
        catch (Exception ex)
        {
            _completion.SetException(ex);
        }
    }

    private sealed class CompiledAwaitPump : SynchronizationContext, ICompiledAwaitPump, IDisposable
    {
        private readonly Queue<WorkItem> _queue = new();
        private readonly AutoResetEvent _signal = new(false);
        private readonly int _ownerThreadId = Environment.CurrentManagedThreadId;
        private bool _disposed;

        /// <summary>Whether this run had to wait for a binding that did not complete synchronously.</summary>
        public bool Waited { get; private set; }

        public SandboxValue RunToCompletion(ValueTask<SandboxValue> pending, CancellationToken cancellationToken)
        {
            var task = pending.AsTask();
            if (!task.IsCompleted)
            {
                Waited = true;
                _ = task.ContinueWith(
                    static (_, state) => ((CompiledAwaitPump)state!).Signal(),
                    this,
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default);
            }

            using var cancellationSignal = cancellationToken.Register(
                static state => ((CompiledAwaitPump)state!).Signal(),
                this);

            while (!task.IsCompleted)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (TryDequeue(out var item))
                {
                    Invoke(item);
                    continue;
                }

                _signal.WaitOne();
            }

            return task.GetAwaiter().GetResult();
        }

        public override void Post(SendOrPostCallback d, object? state)
        {
            ArgumentNullException.ThrowIfNull(d);
            if (!TryEnqueue(new WorkItem(d, state, null)))
            {
                // A host binding that outlived the kernel run (wall-time timeout or cancellation) may still
                // resume an await captured on this pump; run it on the thread pool instead of throwing from
                // the continuation dispatch, which would surface as an unhandled thread-pool exception.
                base.Post(d, state);
            }
        }

        public override void Send(SendOrPostCallback d, object? state)
        {
            ArgumentNullException.ThrowIfNull(d);
            if (Environment.CurrentManagedThreadId == _ownerThreadId)
            {
                d(state);
                return;
            }

            using var waitState = new SendWaitState(this);
            ObjectDisposedException.ThrowIf(!TryEnqueue(new WorkItem(d, state, waitState)), this);
            waitState.Wait();
        }

        public override SynchronizationContext CreateCopy() => this;

        public void Dispose()
        {
            WorkItem[] pending;
            lock (_queue)
            {
                if (_disposed)
                {
                    return;
                }

                _disposed = true;
                pending = _queue.ToArray();
                _queue.Clear();
            }

            foreach (var item in pending)
            {
                if (item.WaitState is null)
                {
                    // Forward queued posts (e.g. await continuations of a binding abandoned on timeout) to
                    // the thread pool so their finally blocks still run; the pump no longer retains them.
                    // The disposing thread's execution context is not theirs, so do not flow it.
                    ThreadPool.UnsafeQueueUserWorkItem(
                        static work => work.Callback(work.State), item, preferLocal: false);
                }
                else
                {
                    item.WaitState.CancelDisposed();
                }
            }

            _signal.Dispose();
        }

        private void Signal()
        {
            try
            {
                _signal.Set();
            }
            catch (ObjectDisposedException)
            {
                ObjectDisposedException.ThrowIf(!_disposed, this);
            }
        }

        private bool TryEnqueue(WorkItem item)
        {
            lock (_queue)
            {
                if (_disposed)
                {
                    return false;
                }

                _queue.Enqueue(item);
                Signal();
                return true;
            }
        }

        private bool TryDequeue(out WorkItem item)
        {
            lock (_queue)
            {
                if (_queue.Count > 0)
                {
                    item = _queue.Dequeue();
                    return true;
                }
            }

            item = default;
            return false;
        }

        private static void Invoke(WorkItem item)
        {
            if (item.WaitState is null)
            {
                item.Callback(item.State);
                return;
            }

            ExceptionDispatchInfo? error = null;
            try
            {
                item.Callback(item.State);
            }
            catch (Exception ex)
            {
                error = ExceptionDispatchInfo.Capture(ex);
            }
            finally
            {
                item.WaitState.Complete(error);
            }
        }

        private sealed class SendWaitState(CompiledAwaitPump owner) : IDisposable
        {
            private readonly ManualResetEventSlim _completed = new();
            private ExceptionDispatchInfo? _error;

            public void Wait()
            {
                _completed.Wait();
                _error?.Throw();
            }

            public void Complete(ExceptionDispatchInfo? error)
            {
                _error = error;
                _completed.Set();
            }

            public void CancelDisposed()
                => Complete(ExceptionDispatchInfo.Capture(new ObjectDisposedException(owner.GetType().FullName)));

            public void Dispose() => _completed.Dispose();
        }

        private readonly record struct WorkItem(
            SendOrPostCallback Callback,
            object? State,
            SendWaitState? WaitState);
    }
}
