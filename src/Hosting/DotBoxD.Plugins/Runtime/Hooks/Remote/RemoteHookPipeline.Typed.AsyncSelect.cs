using System.Runtime.CompilerServices;
using DotBoxD.Plugins.Runtime.Hooks;

namespace DotBoxD.Plugins.Runtime;

public sealed partial class RemoteHookPipeline<TEvent, TContext>
{
    /// <summary>Projects the flowing element with an async lambda, which can await the server's own calls.</summary>
    [OverloadResolutionPriority(1)]
    public RemoteHookStage<TEvent, TNext, TContext> Select<TNext>(
        Func<TEvent, TContext, ValueTask<TNext>> projection,
        [IRBodyOf(nameof(projection))] IRFunc<TEvent, TContext, TNext>? irProjection = null)
    {
        ArgumentNullException.ThrowIfNull(projection);
        return new RemoteHookStage<TEvent, TNext, TContext>(
            WithInner(_inner.AppendStep(irProjection, nameof(irProjection))));
    }
}
