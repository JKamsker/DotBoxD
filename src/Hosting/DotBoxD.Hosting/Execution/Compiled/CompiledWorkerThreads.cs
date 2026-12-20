namespace DotBoxD.Hosting.Execution.Compiled;

/// <summary>
/// Dedicated threads for compiled runs that may block on a pending async host binding. A run blocks its thread
/// while it pumps that binding, so it must not borrow a thread-pool thread; but starting a new OS thread for every
/// run costs far more than a short kernel. Finished threads park here and take the next run. The caller's
/// <see cref="ExecutionContext"/> flows into each run exactly as it would into a freshly started thread, and the
/// worker's own context is restored afterwards, so nothing one run sets leaks into the next.
/// </summary>
internal sealed class CompiledWorkerThreads
{
    private static readonly TimeSpan IdleTimeout = TimeSpan.FromSeconds(30);
    private static readonly int MaxIdle = Math.Max(2, Environment.ProcessorCount);

    // Most recently parked last: reusing the warmest thread keeps the others idle long enough to retire.
    private static readonly List<CompiledWorkerThreads> Idle = [];

    private readonly SemaphoreSlim _ready = new(0, 1);

    // The worker thread's own (empty) context, used for runs whose caller suppressed flow.
    private ExecutionContext? _baseline;
    private ExecutionContext? _context;
    private Action? _work;

    private CompiledWorkerThreads()
    {
    }

    internal static int IdleCount
    {
        get
        {
            lock (Idle)
            {
                return Idle.Count;
            }
        }
    }

    /// <summary>Runs <paramref name="work"/> on a dedicated thread. <paramref name="work"/> must not throw.</summary>
    public static void Run(Action work)
    {
        ArgumentNullException.ThrowIfNull(work);
        var context = ExecutionContext.Capture();
        CompiledWorkerThreads? worker = null;
        lock (Idle)
        {
            if (Idle.Count > 0)
            {
                worker = Idle[^1];
                Idle.RemoveAt(Idle.Count - 1);
            }
        }

        if (worker is null)
        {
            worker = new CompiledWorkerThreads { _work = work, _context = context };
            new Thread(worker.Loop)
            {
                IsBackground = true,
                Name = "DotBoxD compiled async worker"
            }.UnsafeStart();
            return;
        }

        worker._work = work;
        worker._context = context;
        worker._ready.Release();
    }

    private void Loop()
    {
        _baseline = ExecutionContext.Capture();
        while (true)
        {
            RunOne();
            if (!Park())
            {
                _ready.Dispose();
                return;
            }
        }
    }

    private void RunOne()
    {
        var work = _work!;
        var context = _context;
        _work = null;
        _context = null;

        // Flow suppressed by the caller: run with the thread's empty context, as a new thread would. Running inside
        // ExecutionContext.Run either way undoes whatever the run sets, so it cannot leak into the next run.
        ExecutionContext.Run(context ?? _baseline!, static state => ((Action)state!)(), work);
    }

    // Returns false when the thread should exit: the idle list is full, or nobody claimed it within the timeout.
    private bool Park()
    {
        lock (Idle)
        {
            if (Idle.Count >= MaxIdle)
            {
                return false;
            }

            Idle.Add(this);
        }

        if (_ready.Wait(IdleTimeout))
        {
            return true;
        }

        lock (Idle)
        {
            if (Idle.Remove(this))
            {
                return false;
            }
        }

        // A caller claimed this thread just as it timed out; its Release is on the way.
        _ready.Wait();
        return true;
    }
}
