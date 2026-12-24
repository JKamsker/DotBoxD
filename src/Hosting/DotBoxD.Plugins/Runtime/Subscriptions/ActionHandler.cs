namespace DotBoxD.Plugins.Runtime.Subscriptions;

/// <summary>Adapts the synchronous handler overloads to the one asynchronous shape the pipelines run.</summary>
internal static class ActionHandler
{
    public static Func<TValue, TContext, ValueTask> ToAsync<TValue, TContext>(Action<TValue, TContext> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        return (value, context) =>
        {
            handler(value, context);
            return ValueTask.CompletedTask;
        };
    }

    public static Func<TValue, TContext, ValueTask> ToAsync<TValue, TContext>(Action<TValue> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        return (value, _) =>
        {
            handler(value);
            return ValueTask.CompletedTask;
        };
    }
}
