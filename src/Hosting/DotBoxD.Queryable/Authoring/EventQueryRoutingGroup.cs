using System.Text;

namespace DotBoxD.Queryable.Authoring;

/// <summary>Subscriptions whose equality predicates cover the same members, indexed by their expected values.</summary>
internal sealed class EventQueryRoutingGroup<TEvent>
{
    private readonly EventQueryBucketNode<TEvent> _byValue;

    private EventQueryRoutingGroup(EventQueryRoutingPath[] paths, EventQueryBucketNode<TEvent> byValue)
    {
        Paths = paths;
        _byValue = byValue;
    }

    public EventQueryRoutingPath[] Paths { get; }
    public long FirstRegistrationOrder => _byValue.FirstRegistrationOrder;

    public static EventQueryRoutingGroup<TEvent> Create(
        EventQueryRoutingPath[] paths, string compositeKey, EventQuerySubscriptionEntry<TEvent> entry)
        => With(paths, null, compositeKey, entry);

    // Published groups are never mutated. The index shares all but a few nodes with the older snapshot.
    public EventQueryRoutingGroup<TEvent> With(string compositeKey, EventQuerySubscriptionEntry<TEvent> entry)
        => With(Paths, _byValue, compositeKey, entry);

    public EventQueryRoutingGroup<TEvent>? Without(string compositeKey, EventQuerySubscriptionEntry<TEvent> entry)
        => EventQueryBucketNode<TEvent>.Remove(_byValue, compositeKey, entry) is { } byValue
            ? new(Paths, byValue)
            : null;

    public bool TryGet(StringBuilder compositeKey, out EventQueryEntryNode<TEvent> bucket)
    {
        // A warmed builder normally has a single chunk. Borrow its span only for
        // this synchronous lookup, before the dispatcher's finally clears it.
        var chunks = compositeKey.GetChunks();
        var leaf = chunks.MoveNext() && chunks.Current.Length == compositeKey.Length
            ? _byValue.Find(chunks.Current.Span)
            : _byValue.Find(compositeKey.ToString());
        bucket = leaf?.Bucket!;
        return leaf is not null;
    }

    private static EventQueryRoutingGroup<TEvent> With(
        EventQueryRoutingPath[] paths,
        EventQueryBucketNode<TEvent>? byValue,
        string compositeKey,
        EventQuerySubscriptionEntry<TEvent> entry)
    {
        // Share one key string between all subscriptions of a bucket.
        var key = byValue?.Find(compositeKey)?.Key ?? compositeKey;
        entry.BindRoute(paths, key);
        return new(paths, EventQueryBucketNode<TEvent>.Add(byValue, key, entry));
    }
}
