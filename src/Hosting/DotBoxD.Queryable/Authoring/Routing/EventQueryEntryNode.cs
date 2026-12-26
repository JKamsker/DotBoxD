namespace DotBoxD.Queryable.Authoring;

/// <summary>
/// An immutable, never-empty sequence of subscriptions in registration order, stored as a wide tree.
/// Appending or removing copies only the path to one leaf, so older snapshots keep every other node.
/// The first <see cref="MaxWidth"/> subscriptions share one flat leaf, and removals merge sparse neighbours so
/// that iteration stays mostly flat. A null reference is the empty sequence.
/// </summary>
internal sealed class EventQueryEntryNode<TEvent>
{
    private const int MaxWidth = 32;

    // Half of the maximum, so that a merged node does not overflow again on the next few appends.
    private const int MaxMergedWidth = MaxWidth / 2;

    // Exactly one is set. All leaves are at the same depth.
    private readonly EventQuerySubscriptionEntry<TEvent>[]? _entries;
    private readonly EventQueryEntryNode<TEvent>[]? _children;

    private EventQueryEntryNode(EventQuerySubscriptionEntry<TEvent>[] entries)
    {
        _entries = entries;
        FirstRegistrationOrder = entries[0].RegistrationOrder;
    }

    private EventQueryEntryNode(EventQueryEntryNode<TEvent>[] children)
    {
        _children = children;
        FirstRegistrationOrder = children[0].FirstRegistrationOrder;
    }

    public long FirstRegistrationOrder { get; }

    private int Width => _children?.Length ?? _entries!.Length;

    /// <summary>The earliest run of subscriptions. Continue with <see cref="LeafAfter"/>.</summary>
    public EventQuerySubscriptionEntry<TEvent>[] FirstLeaf
    {
        get
        {
            var node = this;
            while (node._children is { } children)
            {
                node = children[0];
            }

            return node._entries!;
        }
    }

    /// <summary>Appends a subscription, which must be registered later than every existing one.</summary>
    public static EventQueryEntryNode<TEvent> Append(
        EventQueryEntryNode<TEvent>? root, EventQuerySubscriptionEntry<TEvent> entry)
    {
        if (root is null)
        {
            return new([entry]);
        }

        var updated = root.Append(entry, out var overflow);
        return overflow is null ? updated : new([updated, overflow]);
    }

    /// <summary>Removes a subscription that is in the sequence. Returns null when it was the last one.</summary>
    public static EventQueryEntryNode<TEvent>? Remove(
        EventQueryEntryNode<TEvent> root, EventQuerySubscriptionEntry<TEvent> entry)
    {
        var updated = root.Remove(entry.RegistrationOrder);
        while (updated?._children is { Length: 1 } children)
        {
            updated = children[0];
        }

        return updated;
    }

    /// <summary>
    /// Finds the run that follows the one containing <paramref name="registrationOrder"/>. Resuming by
    /// order needs no traversal stack, so a publish can hold its position across awaits without allocating.
    /// </summary>
    public EventQuerySubscriptionEntry<TEvent>[]? LeafAfter(long registrationOrder)
    {
        EventQueryEntryNode<TEvent>? next = null;
        var node = this;
        while (node._children is { } children)
        {
            var index = FindChild(children, registrationOrder);
            if (index + 1 < children.Length)
            {
                next = children[index + 1];
            }

            node = children[index];
        }

        return next?.FirstLeaf;
    }

    private EventQueryEntryNode<TEvent> Append(
        EventQuerySubscriptionEntry<TEvent> entry, out EventQueryEntryNode<TEvent>? overflow)
    {
        overflow = null;
        if (_children is null)
        {
            if (_entries!.Length < MaxWidth)
            {
                return new([.. _entries, entry]);
            }

            overflow = new([entry]);
            return this;
        }

        var updated = _children[^1].Append(entry, out var childOverflow);
        if (childOverflow is null)
        {
            return new(EventQueryArrays.Replace(_children, _children.Length - 1, updated));
        }

        // An overflowing child is unchanged, so only its new sibling has to be linked.
        if (_children.Length < MaxWidth)
        {
            return new([.. _children, childOverflow]);
        }

        overflow = new([childOverflow]);
        return this;
    }

    private EventQueryEntryNode<TEvent>? Remove(long registrationOrder)
    {
        if (_children is null)
        {
            var position = Array.FindIndex(_entries!, entry => entry.RegistrationOrder == registrationOrder);
            return _entries!.Length == 1 ? null : new(EventQueryArrays.RemoveAt(_entries, position));
        }

        var index = FindChild(_children, registrationOrder);
        if (_children[index].Remove(registrationOrder) is { } updated)
        {
            return ReplaceOrMerge(_children, index, updated);
        }

        return _children.Length == 1 ? null : new(EventQueryArrays.RemoveAt(_children, index));
    }

    private static EventQueryEntryNode<TEvent> ReplaceOrMerge(
        EventQueryEntryNode<TEvent>[] children, int index, EventQueryEntryNode<TEvent> updated)
    {
        if (index > 0 && children[index - 1].Width + updated.Width <= MaxMergedWidth)
        {
            index--;
            updated = Concat(children[index], updated);
        }
        else if (index + 1 < children.Length && updated.Width + children[index + 1].Width <= MaxMergedWidth)
        {
            updated = Concat(updated, children[index + 1]);
        }
        else
        {
            return new(EventQueryArrays.Replace(children, index, updated));
        }

        var merged = EventQueryArrays.RemoveAt(children, index + 1);
        merged[index] = updated;
        return new(merged);
    }

    // Siblings have the same depth, so both are leaves or both are not.
    private static EventQueryEntryNode<TEvent> Concat(EventQueryEntryNode<TEvent> left, EventQueryEntryNode<TEvent> right)
        => left._children is { } children
            ? new([.. children, .. right._children!])
            : new([.. left._entries!, .. right._entries!]);

    private static int FindChild(EventQueryEntryNode<TEvent>[] children, long registrationOrder)
    {
        var low = 0;
        var high = children.Length - 1;
        while (low < high)
        {
            var middle = (low + high + 1) / 2;
            if (children[middle].FirstRegistrationOrder <= registrationOrder)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        return low;
    }
}
