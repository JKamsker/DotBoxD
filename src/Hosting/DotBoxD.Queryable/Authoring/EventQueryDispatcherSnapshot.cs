using System.Text;
using DotBoxD.Queryable.Execution;

namespace DotBoxD.Queryable.Authoring;

internal sealed class EventQueryDispatcherSnapshot<TEvent>
{
    public static readonly EventQueryDispatcherSnapshot<TEvent> Empty = new(null, [], 0);

    private const string Separator = "\u0001";
    private const int MaxRetainedKeyCapacity = 1024;

    private readonly EventQueryEntryNode<TEvent>? _broad;
    private readonly EventQueryRoutingGroup<TEvent>[] _groups;
    private readonly long _nextOrder;

    private EventQueryDispatcherSnapshot(EventQueryEntryNode<TEvent>? broad, EventQueryRoutingGroup<TEvent>[] groups, long nextOrder)
    {
        _broad = broad;
        _groups = groups;
        _nextOrder = nextOrder;
    }

    public bool IsEmpty => _broad is null && _groups.Length == 0;

    public EventQueryEntryNode<TEvent>? Broad => _broad;
    public EventQueryRoutingGroup<TEvent>[] Groups => _groups;
    public EventQueryDispatcherSnapshot<TEvent> With(
        EventQuerySubscriptionEntry<TEvent> entry, ReadOnlySpan<EventQueryRoutingKey> keys)
    {
        entry.RegistrationOrder = _nextOrder;
        if (keys.IsEmpty)
        {
            return new(EventQueryEntryNode<TEvent>.Append(_broad, entry), _groups, _nextOrder + 1);
        }

        var (paths, key) = Route(keys);
        var index = FindGroupIndex(paths);
        if (index < 0)
        {
            return new(_broad, [.. _groups, EventQueryRoutingGroup<TEvent>.Create(paths, key, entry)], _nextOrder + 1);
        }

        return new(_broad, EventQueryArrays.Replace(_groups, index, _groups[index].With(key, entry)), _nextOrder + 1);
    }

    public EventQueryDispatcherSnapshot<TEvent> Without(EventQuerySubscriptionEntry<TEvent> entry)
    {
        if (entry.RegisteredRoute is not { } route)
        {
            return new(EventQueryEntryNode<TEvent>.Remove(_broad!, entry), _groups, _nextOrder);
        }

        var index = FindGroupIndex(route.Paths);
        var updated = _groups[index].Without(route.CompositeKey, entry);
        EventQueryRoutingGroup<TEvent>[] groups;
        if (updated is null)
        {
            groups = EventQueryArrays.RemoveAt(_groups, index);
        }
        else
        {
            groups = EventQueryArrays.Replace(_groups, index, updated);
            if (updated.FirstRegistrationOrder != _groups[index].FirstRegistrationOrder)
            {
                Array.Sort(groups, static (left, right) => left.FirstRegistrationOrder.CompareTo(right.FirstRegistrationOrder));
            }
        }

        return new(_broad, groups, _nextOrder);
    }

    private int FindGroupIndex(EventQueryRoutingPath[] paths)
    {
        for (var i = 0; i < _groups.Length; i++)
        {
            // The group identity includes each path's numeric comparison domain.
            if (_groups[i].Paths.AsSpan().SequenceEqual(paths))
            {
                return i;
            }
        }

        return -1;
    }

    private static (EventQueryRoutingPath[] Paths, string Key) Route(ReadOnlySpan<EventQueryRoutingKey> keys)
    {
        var paths = new EventQueryRoutingPath[keys.Length];
        var builder = new StringBuilder();
        for (var i = 0; i < keys.Length; i++)
        {
            var key = keys[i];
            paths[i] = new EventQueryRoutingPath(key.Path, key.NumericRouting);
            key.AppendValueToken(builder);
            builder.Append(Separator);
        }

        return (paths, builder.ToString());
    }

    // Reused on the hot TryGetBucket path; nested same-thread calls allocate their own builder.
    [ThreadStatic] private static StringBuilder? _eventKeyBuilder;
    [ThreadStatic] private static bool _eventKeyBuilderInUse;

    public static bool TryGetBucket(
        EventQueryRoutingGroup<TEvent> group,
        TEvent e,
        MemberValueReader reader,
        CancellationToken cancellationToken,
        out EventQueryEntryNode<TEvent> bucket)
    {
        var reuseThreadBuilder = !_eventKeyBuilderInUse;
        var builder = reuseThreadBuilder ? _eventKeyBuilder ??= new StringBuilder() : new StringBuilder();
        if (reuseThreadBuilder)
        {
            _eventKeyBuilderInUse = true;
        }

        try
        {
            builder.Clear();
            foreach (var path in group.Paths)
            {
                var value = reader.Read(e!, path.Path);
                cancellationToken.ThrowIfCancellationRequested();
                if (!EventQueryRoutingKey.TryAppendRuntimeValue(builder, value, path.NumericRouting))
                {
                    bucket = null!;
                    return false;
                }

                builder.Append(Separator);
            }

            return group.TryGet(builder, out bucket);
        }
        catch (InvalidOperationException)
        {
            bucket = null!;
            return false;
        }
        finally
        {
            if (reuseThreadBuilder)
            {
                // Bound the buffer retained per thread/event type after a transient large key.
                // Discard before Clear, which can consolidate large chunks into another large buffer.
                if (builder.Capacity > MaxRetainedKeyCapacity)
                {
                    _eventKeyBuilder = null;
                }
                else
                {
                    builder.Clear();
                }

                _eventKeyBuilderInUse = false;
            }
        }
    }
}
