using System.Text;

namespace DotBoxD.Queryable.Authoring;

internal sealed class EventQueryRoutingGroup<TEvent>
{
    private readonly Dictionary<string, List<EventQuerySubscriptionEntry<TEvent>>> _byValue;

    public EventQueryRoutingGroup(string key, EventQueryRoutingPath[] paths)
        : this(key, paths, new(StringComparer.Ordinal), long.MaxValue)
    {
    }

    private EventQueryRoutingGroup(string key, EventQueryRoutingPath[] paths,
        Dictionary<string, List<EventQuerySubscriptionEntry<TEvent>>> byValue, long firstRegistrationOrder)
    {
        Key = key;
        Paths = paths;
        _byValue = byValue;
        FirstRegistrationOrder = firstRegistrationOrder;
    }

    public string Key { get; }
    public EventQueryRoutingPath[] Paths { get; }
    public long FirstRegistrationOrder { get; }

    public EventQueryRoutingGroup<TEvent> With(string compositeKey, EventQuerySubscriptionEntry<TEvent> entry)
    {
        // Published groups and buckets are never mutated. Copy only the affected group
        // and bucket, sharing the remaining buckets with readers of the older snapshot.
        var byValue = new Dictionary<string, List<EventQuerySubscriptionEntry<TEvent>>>(_byValue, StringComparer.Ordinal);
        var lookup = _byValue.GetAlternateLookup<ReadOnlySpan<char>>();
        var bucket = lookup.TryGetValue(compositeKey, out var existingKey, out var previous)
            ? new List<EventQuerySubscriptionEntry<TEvent>>(previous.Count + 1)
            : [];
        if (previous is not null)
        {
            bucket.AddRange(previous);
        }

        entry.BindRoute(Key, existingKey ?? compositeKey);
        bucket.Add(entry);
        byValue[compositeKey] = bucket;
        return new EventQueryRoutingGroup<TEvent>(Key, Paths, byValue, Math.Min(FirstRegistrationOrder, entry.RegistrationOrder));
    }

    public EventQueryRoutingGroup<TEvent>? Without(string compositeKey, EventQuerySubscriptionEntry<TEvent> entry)
    {
        var previous = _byValue[compositeKey];
        if (previous.Count == 1 && _byValue.Count == 1)
        {
            return null;
        }

        var byValue = new Dictionary<string, List<EventQuerySubscriptionEntry<TEvent>>>(_byValue, StringComparer.Ordinal);
        if (previous.Count == 1)
        {
            byValue.Remove(compositeKey);
        }
        else
        {
            var bucket = new List<EventQuerySubscriptionEntry<TEvent>>(previous);
            bucket.Remove(entry);
            byValue[compositeKey] = bucket;
        }

        var firstOrder = entry.RegistrationOrder == FirstRegistrationOrder
            ? byValue.Values.Min(entries => entries[0].RegistrationOrder)
            : FirstRegistrationOrder;
        return new EventQueryRoutingGroup<TEvent>(Key, Paths, byValue, firstOrder);
    }

    public bool TryGet(StringBuilder compositeKey, out List<EventQuerySubscriptionEntry<TEvent>> bucket)
    {
        // A warmed builder normally has a single chunk. Borrow its span only for
        // this synchronous lookup, before the dispatcher's finally clears it.
        var chunks = compositeKey.GetChunks();
        if (chunks.MoveNext() && chunks.Current.Length == compositeKey.Length)
        {
            return _byValue.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(chunks.Current.Span, out bucket!);
        }

        return _byValue.TryGetValue(compositeKey.ToString(), out bucket!);
    }
}
