using System.Numerics;

namespace DotBoxD.Queryable.Authoring;

/// <summary>
/// An immutable, never-empty hash trie from composite key to bucket. Each branch consumes six hash bits,
/// so a change copies a few small nodes instead of the whole index, and older snapshots keep the rest.
/// Unlike the framework's immutable dictionaries it can be probed with a span, which keeps publishing
/// free of key allocations. A null reference is the empty map.
/// </summary>
internal sealed class EventQueryBucketNode<TEvent>
{
    private const int BitsPerLevel = 6;
    private const uint LevelMask = (1u << BitsPerLevel) - 1;

    // A branch sets only these two: bit n of the bitmap says that hash digit n has a child.
    private readonly EventQueryBucketNode<TEvent>[]? _children;
    private readonly ulong _bitmap;

    // A leaf holds one key, and links to any other keys that share its full 32-bit hash.
    private readonly uint _hash;
    private readonly EventQueryBucketNode<TEvent>? _nextCollision;

    private EventQueryBucketNode(ulong bitmap, EventQueryBucketNode<TEvent>[] children)
    {
        _bitmap = bitmap;
        _children = children;
        Key = null!;
        Bucket = null!;
        FirstRegistrationOrder = long.MaxValue;
        foreach (var child in children)
        {
            FirstRegistrationOrder = Math.Min(FirstRegistrationOrder, child.FirstRegistrationOrder);
        }
    }

    private EventQueryBucketNode(
        uint hash, string key, EventQueryEntryNode<TEvent> bucket, EventQueryBucketNode<TEvent>? nextCollision)
    {
        _hash = hash;
        _nextCollision = nextCollision;
        Key = key;
        Bucket = bucket;
        FirstRegistrationOrder = Math.Min(
            bucket.FirstRegistrationOrder, nextCollision?.FirstRegistrationOrder ?? long.MaxValue);
    }

    /// <summary>The leaf's composite key. Only leaves are returned by <see cref="Find"/>.</summary>
    public string Key { get; }

    public EventQueryEntryNode<TEvent> Bucket { get; }

    /// <summary>The earliest registration anywhere below this node.</summary>
    public long FirstRegistrationOrder { get; }

    public EventQueryBucketNode<TEvent>? Find(ReadOnlySpan<char> key)
    {
        var node = this;
        if (node._children is not null)
        {
            var hash = Hash(key);
            var remaining = hash;
            while (node._children is { } children)
            {
                var bit = 1ul << (int)(remaining & LevelMask);
                if ((node._bitmap & bit) == 0)
                {
                    return null;
                }

                node = children[ChildIndex(node._bitmap, bit)];
                remaining >>= BitsPerLevel;
            }

            // Reject most misses without loading the key string.
            if (node._hash != hash)
            {
                return null;
            }
        }

        while (!key.SequenceEqual(node.Key))
        {
            if (node._nextCollision is not { } next)
            {
                return null;
            }

            node = next;
        }

        return node;
    }

    public static EventQueryBucketNode<TEvent> Add(
        EventQueryBucketNode<TEvent>? root, string key, EventQuerySubscriptionEntry<TEvent> entry)
        => Add(root, Hash(key), 0, key, entry);

    /// <summary>Removes a subscription registered under <paramref name="key"/>. Returns null when the map empties.</summary>
    public static EventQueryBucketNode<TEvent>? Remove(
        EventQueryBucketNode<TEvent> root, string key, EventQuerySubscriptionEntry<TEvent> entry)
        => root.Remove(Hash(key), 0, key, entry);

    private static uint Hash(ReadOnlySpan<char> key) => (uint)string.GetHashCode(key, StringComparison.Ordinal);

    private static ulong Digit(uint hash, int shift) => 1ul << (int)((hash >> shift) & LevelMask);

    private static int ChildIndex(ulong bitmap, ulong bit) => BitOperations.PopCount(bitmap & (bit - 1));

    private static EventQueryBucketNode<TEvent> Add(
        EventQueryBucketNode<TEvent>? node, uint hash, int shift, string key, EventQuerySubscriptionEntry<TEvent> entry)
    {
        if (node is null)
        {
            return new(hash, key, EventQueryEntryNode<TEvent>.Append(null, entry), nextCollision: null);
        }

        if (node._children is { } children)
        {
            var bit = Digit(hash, shift);
            var index = ChildIndex(node._bitmap, bit);
            return (node._bitmap & bit) == 0
                ? new(node._bitmap | bit, EventQueryArrays.InsertAt(children, index, Add(null, hash, shift, key, entry)))
                : new(node._bitmap, EventQueryArrays.Replace(
                    children, index, Add(children[index], hash, shift + BitsPerLevel, key, entry)));
        }

        if (node._hash != hash)
        {
            return Join(node, Add(null, hash, shift, key, entry), shift);
        }

        return string.Equals(node.Key, key, StringComparison.Ordinal)
            ? new(hash, node.Key, EventQueryEntryNode<TEvent>.Append(node.Bucket, entry), node._nextCollision)
            : new(hash, node.Key, node.Bucket, Add(node._nextCollision, hash, shift, key, entry));
    }

    private static EventQueryBucketNode<TEvent> Join(
        EventQueryBucketNode<TEvent> left, EventQueryBucketNode<TEvent> right, int shift)
    {
        var leftBit = Digit(left._hash, shift);
        var rightBit = Digit(right._hash, shift);
        if (leftBit == rightBit)
        {
            return new(leftBit, [Join(left, right, shift + BitsPerLevel)]);
        }

        return new(leftBit | rightBit, leftBit < rightBit ? [left, right] : [right, left]);
    }

    private EventQueryBucketNode<TEvent>? Remove(
        uint hash, int shift, string key, EventQuerySubscriptionEntry<TEvent> entry)
    {
        if (_children is not null)
        {
            return RemoveFromChild(hash, shift, key, entry);
        }

        if (!string.Equals(Key, key, StringComparison.Ordinal))
        {
            return new(hash, Key, Bucket, _nextCollision!.Remove(hash, shift, key, entry));
        }

        return EventQueryEntryNode<TEvent>.Remove(Bucket, entry) is { } bucket
            ? new(hash, Key, bucket, _nextCollision)
            : _nextCollision;
    }

    private EventQueryBucketNode<TEvent>? RemoveFromChild(
        uint hash, int shift, string key, EventQuerySubscriptionEntry<TEvent> entry)
    {
        var bit = Digit(hash, shift);
        var index = ChildIndex(_bitmap, bit);
        var updated = _children![index].Remove(hash, shift + BitsPerLevel, key, entry);
        if (updated is null)
        {
            if (_children.Length == 1)
            {
                return null;
            }

            var remaining = EventQueryArrays.RemoveAt(_children, index);
            return Collapse(remaining) ?? new(_bitmap & ~bit, remaining);
        }

        var children = EventQueryArrays.Replace(_children, index, updated);
        return Collapse(children) ?? new(_bitmap, children);
    }

    // A lone leaf can move up any number of levels, because it carries its whole hash. This keeps
    // lookups as shallow after removals as if the removed keys had never been registered.
    private static EventQueryBucketNode<TEvent>? Collapse(EventQueryBucketNode<TEvent>[] children)
        => children is [{ _children: null } leaf] ? leaf : null;
}
