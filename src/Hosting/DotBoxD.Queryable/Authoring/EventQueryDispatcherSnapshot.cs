using System.Text;
using DotBoxD.Queryable.Execution;

namespace DotBoxD.Queryable.Authoring;

internal sealed class EventQueryDispatcherSnapshot<TEvent>
{
    public static readonly EventQueryDispatcherSnapshot<TEvent> Empty = new([], [], 0);

    private const string Separator = "\u0001";
    private const int MaxRetainedKeyCapacity = 1024;

    private readonly EventQuerySubscriptionEntry<TEvent>[] _broad;
    private readonly EventQueryRoutingGroup<TEvent>[] _groups;
    private readonly long _nextOrder;

    private EventQueryDispatcherSnapshot(EventQuerySubscriptionEntry<TEvent>[] broad, EventQueryRoutingGroup<TEvent>[] groups, long nextOrder)
    {
        _broad = broad;
        _groups = groups;
        _nextOrder = nextOrder;
    }

    public bool IsEmpty => _broad.Length == 0 && _groups.Length == 0;

    public EventQuerySubscriptionEntry<TEvent>[] Broad => _broad;
    public EventQueryRoutingGroup<TEvent>[] Groups => _groups;
    public EventQueryDispatcherSnapshot<TEvent> With(EventQuerySubscriptionEntry<TEvent> entry)
    {
        entry.RegistrationOrder = _nextOrder;
        if (entry.RoutingKeys.Count == 0)
        {
            return new([.. _broad, entry], _groups, _nextOrder + 1);
        }

        var (paths, groupKey, key) = Route(entry);
        var index = FindGroupIndex(groupKey);
        if (index < 0)
        {
            return new(_broad, [.. _groups, new EventQueryRoutingGroup<TEvent>(groupKey, paths).With(key, entry)], _nextOrder + 1);
        }

        var groups = (EventQueryRoutingGroup<TEvent>[])_groups.Clone();
        groups[index] = groups[index].With(key, entry);
        return new(_broad, groups, _nextOrder + 1);
    }

    public EventQueryDispatcherSnapshot<TEvent> Without(EventQuerySubscriptionEntry<TEvent> entry)
    {
        if (entry.RegisteredRoute is not { } route)
        {
            return new(RemoveAt(_broad, Array.IndexOf(_broad, entry)), _groups, _nextOrder);
        }

        var index = FindGroupIndex(route.GroupKey);
        var updated = _groups[index].Without(route.CompositeKey, entry);
        EventQueryRoutingGroup<TEvent>[] groups;
        if (updated is null)
        {
            groups = RemoveAt(_groups, index);
        }
        else
        {
            groups = (EventQueryRoutingGroup<TEvent>[])_groups.Clone();
            groups[index] = updated;
            if (updated.FirstRegistrationOrder != _groups[index].FirstRegistrationOrder)
            {
                Array.Sort(groups, static (left, right) => left.FirstRegistrationOrder.CompareTo(right.FirstRegistrationOrder));
            }
        }

        return new(_broad, groups, _nextOrder);
    }

    private int FindGroupIndex(string key)
    {
        for (var i = 0; i < _groups.Length; i++)
        {
            if (_groups[i].Key == key)
            {
                return i;
            }
        }

        return -1;
    }

    private static T[] RemoveAt<T>(T[] source, int index)
    {
        if (source.Length == 1)
        {
            return [];
        }

        var result = new T[source.Length - 1];
        Array.Copy(source, result, index);
        Array.Copy(source, index + 1, result, index, result.Length - index);
        return result;
    }

    private static (EventQueryRoutingPath[] Paths, string GroupKey, string Key) Route(EventQuerySubscriptionEntry<TEvent> entry)
    {
        var paths = entry.RoutingKeys.Select(key => new EventQueryRoutingPath(key.Path, key.NumericRouting))
            .OrderBy(path => path.Path, StringComparer.Ordinal).ToArray();
        var groupKey = string.Join(Separator, paths.Select(path => $"{path.NumericRouting}:{path.Path}"));
        return (paths, groupKey, CompositeKey(entry, paths));
    }

    // Reused on the hot TryGetBucket path; nested same-thread calls allocate their own builder.
    [ThreadStatic] private static StringBuilder? _eventKeyBuilder;
    [ThreadStatic] private static bool _eventKeyBuilderInUse;

    private static string CompositeKey(EventQuerySubscriptionEntry<TEvent> entry, EventQueryRoutingPath[] sortedPaths)
    {
        var builder = new StringBuilder();
        foreach (var path in sortedPaths)
        {
            var key = entry.RoutingKeys.First(k => k.Path == path.Path);
            key.AppendValueToken(builder);
            builder.Append(Separator);
        }

        return builder.ToString();
    }

    public static bool TryGetBucket(
        EventQueryRoutingGroup<TEvent> group,
        TEvent e,
        MemberValueReader reader,
        CancellationToken cancellationToken,
        out List<EventQuerySubscriptionEntry<TEvent>> bucket)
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
