using System.Runtime.CompilerServices;
using DotBoxD.Kernels.Model;
using DotBoxD.Plugins.Kernel;
using DotBoxD.Plugins.Runtime.Subscriptions;

namespace DotBoxD.Plugins.Runtime;

[PipelineSurface(PipelineTransport.Local)]
public class SubscriptionPipeline<TEvent, TContext> : ISubscriptionPipeline<TEvent>
{
    private readonly object _gate = new();
    private volatile Func<TEvent, TContext, ValueTask<bool>>[] _filters = [];
    private readonly IPluginEventAdapter<TEvent> _adapter;
    private readonly IPluginMessageSink _messages;
    private readonly HookContext _defaultRawContext;
    private readonly ServerContextFactory<TContext> _contextFactory;
    private readonly KernelRegistry _kernels;
    private readonly Func<PluginPackage, InstalledKernel>? _installer;
    private readonly Action<SubscriptionDeliveryFault>? _onFault;
    private readonly Action? _throwIfDisposed;
    private readonly KernelHandlerSet<TEvent, TContext> _handlerSet = new();
    private Task? _lastQueuedDelivery;

    internal SubscriptionPipeline(
        IPluginEventAdapter<TEvent> adapter,
        IPluginMessageSink messages,
        ServerContextFactory<TContext> contextFactory,
        KernelRegistry kernels,
        Func<PluginPackage, InstalledKernel>? installer = null,
        Action<SubscriptionDeliveryFault>? onFault = null,
        Action? throwIfDisposed = null)
    {
        _adapter = adapter;
        _messages = messages;
        _defaultRawContext = new HookContext(messages, CancellationToken.None);
        _contextFactory = contextFactory;
        _kernels = kernels;
        _installer = installer;
        _onFault = onFault;
        _throwIfDisposed = throwIfDisposed;
    }

    public SubscriptionPipeline<TEvent, TContext> UseGeneratedChain(PluginPackage package)
    {
        ArgumentNullException.ThrowIfNull(package);
        return UseGeneratedChain(package, shouldInvoke: null);
    }

    internal SubscriptionPipeline<TEvent, TContext> UseGeneratedChain(
        PluginPackage package,
        Func<TEvent, TContext, ValueTask<bool>>? shouldInvoke)
    {
        ArgumentNullException.ThrowIfNull(package);
        if (_installer is null)
        {
            throw new SandboxValidationException([
                new SandboxDiagnostic(
                    "DBXK065",
                    "this subscription pipeline has no installer; create it from a PluginServer to use generated chains.")
            ]);
        }

        var kernel = _installer(package);
        try
        {
            if (shouldInvoke is null)
            {
                return Use(kernel);
            }

            kernel.ValidateFor(_adapter);
            _handlerSet.AddBounded(kernel, async (e, rawContext, context) =>
            {
                if (await shouldInvoke(e, context).ConfigureAwait(false))
                {
                    await kernel.InvokeAsync(_adapter, e, rawContext.CancellationToken).ConfigureAwait(false);
                }
            });
            return this;
        }
        catch
        {
            _kernels.Remove(kernel);
            throw;
        }
    }
    public SubscriptionPipeline<TEvent, TContext> Where(
        Func<TEvent, TContext, bool> filter,
        [IRBodyOf(nameof(filter))] IRFunc<TEvent, TContext, bool>? irFilter = null)
    {
        ArgumentNullException.ThrowIfNull(filter);
        _ = irFilter?.Step;
        return Where((e, context) => ValueTask.FromResult(filter(e, context)));
    }
    public SubscriptionPipeline<TEvent, TContext> Where(Func<TEvent, TContext, ValueTask<bool>> filter)
    {
        ArgumentNullException.ThrowIfNull(filter);
        lock (_gate)
        {
            _filters = [.. _filters, filter];
        }

        return this;
    }
    public SubscriptionPipeline<TEvent, TContext> Where(
        Func<TEvent, bool> filter,
        [IRBodyOf(nameof(filter))] IRFunc<TEvent, bool>? irFilter = null)
    {
        ArgumentNullException.ThrowIfNull(filter);
        _ = irFilter?.Step;
        return Where((e, _) => filter(e));
    }
    public SubscriptionPipeline<TEvent, TContext> Where(Func<TEvent, ValueTask<bool>> filter)
    {
        ArgumentNullException.ThrowIfNull(filter);
        return Where((e, _) => filter(e));
    }
    public SubscriptionPipeline<TEvent, TContext> InvokeHostHandler(Func<TEvent, TContext, ValueTask> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        _handlerSet.Add((e, _, context) => handler(e, context));
        return this;
    }
    public SubscriptionPipeline<TEvent, TContext> InvokeHostHandler(Action<TEvent, TContext> handler)
        => InvokeHostHandler(ActionHandler.ToAsync<TEvent, TContext>(handler));
    public SubscriptionPipeline<TEvent, TContext> InvokeHostHandler(Func<TEvent, ValueTask> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        return InvokeHostHandler((e, _) => handler(e));
    }
    public SubscriptionPipeline<TEvent, TContext> InvokeHostHandler(Action<TEvent> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        return InvokeHostHandler((e, _) => handler(e));
    }
    public SubscriptionPipeline<TEvent, TContext> RunLocal(Func<TEvent, TContext, ValueTask> handler)
        => InvokeHostHandler(handler);
    public SubscriptionPipeline<TEvent, TContext> RunLocal(Action<TEvent, TContext> handler)
        => InvokeHostHandler(handler);
    public SubscriptionPipeline<TEvent, TContext> RunLocal(Func<TEvent, ValueTask> handler)
        => InvokeHostHandler(handler);
    public SubscriptionPipeline<TEvent, TContext> RunLocal(Action<TEvent> handler)
        => InvokeHostHandler(handler);

    internal SubscriptionPipeline<TEvent, TContext> RunLocal(
        Func<TEvent, HookContext, TContext, ValueTask> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        _handlerSet.Add(handler);
        return this;
    }

    /// <summary>Projects the flowing element with an async lambda, which can await the server's own calls.</summary>
    [OverloadResolutionPriority(1)]
    public SubscriptionStage<TEvent, TNext, TContext> Select<TNext>(
        Func<TEvent, TContext, ValueTask<TNext>> projection,
        [IRBodyOf(nameof(projection))] IRFunc<TEvent, TContext, TNext>? irProjection = null)
    {
        ArgumentNullException.ThrowIfNull(projection);
        _ = irProjection?.Step;
        return new SubscriptionStage<TEvent, TNext, TContext>(
            this,
            async (e, ctx) => (true, await projection(e, ctx).ConfigureAwait(false)));
    }
    public SubscriptionStage<TEvent, TNext, TContext> Select<TNext>(
        Func<TEvent, TContext, TNext> projection,
        [IRBodyOf(nameof(projection))] IRFunc<TEvent, TContext, TNext>? irProjection = null)
    {
        ArgumentNullException.ThrowIfNull(projection);
        _ = irProjection?.Step;
        return new SubscriptionStage<TEvent, TNext, TContext>(
            this,
            (e, ctx) => ValueTask.FromResult((true, projection(e, ctx))));
    }
    public SubscriptionStage<TEvent, TNext, TContext> Select<TNext>(
        Func<TEvent, TNext> projection,
        [IRBodyOf(nameof(projection))] IRFunc<TEvent, TNext>? irProjection = null)
    {
        ArgumentNullException.ThrowIfNull(projection);
        _ = irProjection?.Step;
        return Select((e, _) => projection(e));
    }
    public SubscriptionPipeline<TEvent, TContext> Run(
        Func<TEvent, TContext, ValueTask> handler,
        [IRBodyOf(nameof(handler))] IRKernel? irHandler = null)
    {
        ArgumentNullException.ThrowIfNull(handler);
        return UseGeneratedChain(Hooks.HookLowering.RequiredPackage(irHandler, nameof(irHandler)));
    }

    public SubscriptionPipeline<TEvent, TContext> Run(
        Action<TEvent, TContext> handler,
        [IRBodyOf(nameof(handler))] IRKernel? irHandler = null)
        => Run(ActionHandler.ToAsync<TEvent, TContext>(handler), irHandler);

    public SubscriptionPipeline<TEvent, TContext> Run(
        Func<TEvent, ValueTask> handler,
        [IRBodyOf(nameof(handler))] IRKernel? irHandler = null)
    {
        ArgumentNullException.ThrowIfNull(handler);
        return Run((e, _) => handler(e), irHandler);
    }

    public SubscriptionPipeline<TEvent, TContext> Run(
        Action<TEvent> handler,
        [IRBodyOf(nameof(handler))] IRKernel? irHandler = null)
        => Run(ActionHandler.ToAsync<TEvent, TContext>(handler), irHandler);

    public SubscriptionPipeline<TEvent, TContext> Use(InstalledKernel kernel)
    {
        ArgumentNullException.ThrowIfNull(kernel);
        ThrowIfDisposed();
        kernel.ValidateFor(_adapter);
        ThrowIfDisposed();
        _handlerSet.AddBounded(kernel, (e, rawContext, _) => kernel.InvokeAsync(_adapter, e, rawContext.CancellationToken));
        return this;
    }

    public SubscriptionPipeline<TEvent, TContext> Use(InstalledKernelPool pool)
    {
        ArgumentNullException.ThrowIfNull(pool);
        ThrowIfDisposed();
        pool.ValidateFor(_adapter);
        ThrowIfDisposed();
        _handlerSet.AddBounded(pool, (e, rawContext, _) => pool.InvokeAsync(_adapter, e, rawContext.CancellationToken));
        return this;
    }

    public SubscriptionPipeline<TEvent, TContext> Use<TKernel>() where TKernel : class
        => Use(_kernels.GetByKernelType<TKernel>());

    /// <summary>
    /// Wires a lowered local-terminal subscription chain and pushes each matching projected value across IPC.
    /// Non-matching events never reach <paramref name="push"/>.
    /// </summary>
    public SubscriptionPipeline<TEvent, TContext> UseProjecting(
        InstalledKernel kernel,
        string subscriptionId,
        Hooks.RemoteLocalPush push)
    {
        ArgumentNullException.ThrowIfNull(kernel);
        ArgumentException.ThrowIfNullOrEmpty(subscriptionId);
        ArgumentNullException.ThrowIfNull(push);
        ThrowIfDisposed();
        kernel.ValidateFor(_adapter);
        var wholeEvent = Hooks.LocalCallbackProjection.IsWholeEvent(kernel.Manifest);
        if (wholeEvent)
        {
            Hooks.LocalCallbackProjection.EnsureWholeEventSupported(_adapter);
        }

        ThrowIfDisposed();
        _handlerSet.AddBounded(kernel, (e, rawContext, _) =>
            Hooks.LocalCallbackProjection.PushAsync(kernel, _adapter, e, rawContext, wholeEvent, subscriptionId, push));
        return this;
    }

    internal bool UsesAdapter(IPluginEventAdapter<TEvent> adapter)
        => ReferenceEquals(_adapter, adapter);

    internal bool UsesContextFactory(Func<HookContext, TContext> createContext)
        => _contextFactory.Uses(createContext);

    // Allows integration tests to await the latest fire-and-forget delivery deterministically.
    internal Task? LastQueuedDelivery => Volatile.Read(ref _lastQueuedDelivery);

    bool ISubscriptionPipeline<TEvent>.UsesAdapter(IPluginEventAdapter<TEvent> adapter)
        => UsesAdapter(adapter);

    void IKernelHandlerPipeline.RemoveKernel(InstalledKernel kernel)
        => _handlerSet.Remove(kernel);

    void IKernelHandlerPipeline.RemoveKernelPool(InstalledKernelPool pool)
        => _handlerSet.Remove(pool);

    internal void Publish(TEvent e, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return;
        }

        var filters = _filters;
        var handlers = _handlerSet.Snapshot;
        if (filters.Length == 0 && handlers.Length == 0)
        {
            return;
        }

        var rawContext = cancellationToken.CanBeCanceled
            ? new HookContext(_messages, cancellationToken)
            : _defaultRawContext;
        var onFault = _onFault;
        Volatile.Write(ref _lastQueuedDelivery, SubscriptionDelivery.Queue(filters, handlers, e, rawContext, _contextFactory.Create, onFault, _throwIfDisposed));
    }

    void ISubscriptionPipeline<TEvent>.Publish(TEvent e, CancellationToken cancellationToken)
        => Publish(e, cancellationToken);

    private void ThrowIfDisposed() => _throwIfDisposed?.Invoke();
}
