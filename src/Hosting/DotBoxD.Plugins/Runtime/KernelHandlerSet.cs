using DotBoxD.Plugins.Kernel;

namespace DotBoxD.Plugins.Runtime;

internal sealed class KernelHandlerSet<TEvent, TContext>
{
    private readonly object _gate = new();
    private volatile Func<TEvent, HookContext, TContext, ValueTask>[] _handlers = [];
    private readonly Dictionary<InstalledKernel, List<Func<TEvent, HookContext, TContext, ValueTask>>> _kernelHandlers = [];
    private readonly Dictionary<InstalledKernelPool, List<Func<TEvent, HookContext, TContext, ValueTask>>> _poolHandlers = [];

    public Func<TEvent, HookContext, TContext, ValueTask>[] Snapshot => _handlers;

    public void Add(Func<TEvent, HookContext, TContext, ValueTask> handler)
    {
        lock (_gate)
        {
            _handlers = [.. _handlers, handler];
        }
    }

    public void Add(InstalledKernel kernel, Func<TEvent, HookContext, TContext, ValueTask> handler)
    {
        lock (_gate)
        {
            // Revocation sets the flag before detaching the kernel's handlers (under this gate), so a kernel
            // revoked while it is being wired is either seen here or removed afterward; never left dangling.
            if (kernel.IsRevoked)
            {
                return;
            }

            AddCore(handler);
            if (!_kernelHandlers.TryGetValue(kernel, out var handlers))
            {
                handlers = [];
                _kernelHandlers[kernel] = handlers;
            }

            handlers.Add(handler);
        }
    }

    public void Add(InstalledKernelPool pool, Func<TEvent, HookContext, TContext, ValueTask> handler)
    {
        lock (_gate)
        {
            if (pool.IsRevoked)
            {
                return;
            }

            AddCore(handler);
            if (!_poolHandlers.TryGetValue(pool, out var handlers))
            {
                handlers = [];
                _poolHandlers[pool] = handlers;
            }

            handlers.Add(handler);
        }
    }

    /// <summary>Adds a fire-and-forget plugin handler behind its own bounded delivery lane.</summary>
    public void AddBounded(InstalledKernel kernel, Func<TEvent, HookContext, TContext, ValueTask> handler)
        => Add(kernel, SubscriptionDeliveryLane.Bound(handler));

    /// <inheritdoc cref="AddBounded(InstalledKernel, Func{TEvent, HookContext, TContext, ValueTask})"/>
    public void AddBounded(InstalledKernelPool pool, Func<TEvent, HookContext, TContext, ValueTask> handler)
        => Add(pool, SubscriptionDeliveryLane.Bound(handler));

    public void Remove(InstalledKernel kernel)
    {
        lock (_gate)
        {
            // Only individually-registered kernels (via Add(kernel, ...)) are removable here. A kernel
            // that is merely a pool member was never added on its own, so removal is a no-op; pools are
            // detached as a unit through Remove(InstalledKernelPool).
            if (_kernelHandlers.Remove(kernel, out var handlers))
            {
                _handlers = RemoveHandlers(_handlers, handlers);
            }
        }
    }

    public void Remove(InstalledKernelPool pool)
    {
        lock (_gate)
        {
            RemoveCore(pool);
        }
    }

    private void AddCore(Func<TEvent, HookContext, TContext, ValueTask> handler)
        => _handlers = [.. _handlers, handler];

    private void RemoveCore(InstalledKernelPool pool)
    {
        if (_poolHandlers.Remove(pool, out var handlers))
        {
            _handlers = RemoveHandlers(_handlers, handlers);
        }
    }

    private static Func<TEvent, HookContext, TContext, ValueTask>[] RemoveHandlers(
        Func<TEvent, HookContext, TContext, ValueTask>[] current,
        List<Func<TEvent, HookContext, TContext, ValueTask>> removed)
    {
        var next = new List<Func<TEvent, HookContext, TContext, ValueTask>>(current.Length);
        foreach (var handler in current)
        {
            if (!removed.Contains(handler))
            {
                next.Add(handler);
            }
        }

        return next.Count == current.Length ? current : [.. next];
    }
}
