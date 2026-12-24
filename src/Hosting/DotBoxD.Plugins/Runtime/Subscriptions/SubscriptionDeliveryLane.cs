namespace DotBoxD.Plugins.Runtime;

/// <summary>
/// Bounds the fire-and-forget deliveries one plugin-owned subscription handler may have in flight. Delivery is
/// queued per published event, so without a bound a handler that never completes (for example a remote
/// <c>RunLocal</c> push to a plugin that stops answering) or that is slower than the publish rate would grow the
/// host's pending work without limit. Past the bound the event is dropped for that handler only and reported as a
/// <see cref="SubscriptionOverflowException"/>; other handlers keep receiving it.
/// </summary>
internal sealed class SubscriptionDeliveryLane(int maxInFlight = SubscriptionDeliveryLane.DefaultMaxInFlight)
{
    /// <summary>Deliveries one plugin handler may have in flight before further events are dropped for it.</summary>
    public const int DefaultMaxInFlight = 64;

    private int _inFlight;

    public int InFlight => Volatile.Read(ref _inFlight);

    public bool TryEnter()
    {
        if (Interlocked.Increment(ref _inFlight) <= maxInFlight)
        {
            return true;
        }

        Interlocked.Decrement(ref _inFlight);
        return false;
    }

    public void Exit() => Interlocked.Decrement(ref _inFlight);

    public SubscriptionOverflowException Overflow(Type eventType)
        => new(eventType, maxInFlight);

    /// <summary>Wraps <paramref name="handler"/> so each invocation holds one lane slot until it completes.</summary>
    public static Func<TEvent, HookContext, TContext, ValueTask> Bound<TEvent, TContext>(
        Func<TEvent, HookContext, TContext, ValueTask> handler)
    {
        var lane = new SubscriptionDeliveryLane();
        return (e, rawContext, context) => lane.TryEnter()
            ? lane.RunAsync(handler, e, rawContext, context)
            : ValueTask.FromException(lane.Overflow(typeof(TEvent)));
    }

    private async ValueTask RunAsync<TEvent, TContext>(
        Func<TEvent, HookContext, TContext, ValueTask> handler,
        TEvent e,
        HookContext rawContext,
        TContext context)
    {
        try
        {
            await handler(e, rawContext, context).ConfigureAwait(false);
        }
        finally
        {
            Exit();
        }
    }
}

/// <summary>
/// Reported through the subscription fault observer when an event is dropped for one plugin handler because that
/// handler already has the maximum number of deliveries in flight. It signals a slow or unresponsive plugin; the
/// host and the other subscribers are unaffected.
/// </summary>
public sealed class SubscriptionOverflowException : Exception
{
    public SubscriptionOverflowException()
        : this(typeof(object), SubscriptionDeliveryLane.DefaultMaxInFlight)
    {
    }

    public SubscriptionOverflowException(string message)
        : base(message)
    {
        EventType = typeof(object);
    }

    public SubscriptionOverflowException(string message, Exception innerException)
        : base(message, innerException)
    {
        EventType = typeof(object);
    }

    internal SubscriptionOverflowException(Type eventType, int maxInFlight)
        : base($"A subscription handler for '{eventType.Name}' already has {maxInFlight} deliveries in flight; the event was dropped for that handler.")
    {
        EventType = eventType;
        MaxInFlight = maxInFlight;
    }

    /// <summary>The published event type that was dropped.</summary>
    public Type EventType { get; }

    /// <summary>The in-flight bound that was reached.</summary>
    public int MaxInFlight { get; }
}
