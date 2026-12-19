using DotBoxD.Services.Buffers;
using DotBoxD.Services.Exceptions;

namespace DotBoxD.Services.Streaming.Core;

/// <summary>
/// Tombstones of inbound streams this side ended before their terminal frame arrived, so frames still in flight for
/// them are consumed silently. A stream canceled while its request runs gets a strict tombstone: it lasts until the
/// terminal frame the sender owes in reply to StreamCancel, and the id cannot be reused until then. A stream the peer
/// can no longer be sure to acknowledge (its request ended, or its service never resolved) gets a soft one: it gives
/// way to strict ones and to newer soft ones once the set is full, and to a new stream reusing its id, so a sender
/// that never answers cannot exhaust the set.
/// </summary>
internal sealed class RpcCanceledInboundStreams
{
    internal const int Capacity = 1024;

    private readonly object _gate = new();
    private readonly LinkedList<int> _order = new();
    private readonly LinkedList<int> _soft = new();
    private readonly Dictionary<int, LinkedListNode<int>> _streamIds = new();
    private readonly HashSet<int> _uncredited = new();
    private bool _overflowed;

    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _streamIds.Count;
            }
        }
    }

    internal int TrackingCount
    {
        get
        {
            lock (_gate)
            {
                return _order.Count + _soft.Count;
            }
        }
    }

    public void Add(int streamId)
    {
        lock (_gate)
        {
            ThrowIfOverflowedLocked();
            if (_streamIds.ContainsKey(streamId))
            {
                return;
            }

            if (_streamIds.Count >= Capacity && !TryEvictSoftLocked())
            {
                _overflowed = true;
                ThrowOverflow();
            }

            var node = _order.AddLast(streamId);
            _streamIds.Add(streamId, node);
        }
    }

    /// <summary>
    /// Adds a soft tombstone, evicting the oldest soft one when full; false when the id already has a tombstone or
    /// the set is full of strict ones. Data for a stream that was never <paramref name="credited"/> is still reported.
    /// </summary>
    public bool TryAddSoft(int streamId, bool credited)
    {
        lock (_gate)
        {
            if (_streamIds.ContainsKey(streamId) || (_streamIds.Count >= Capacity && !TryEvictSoftLocked()))
            {
                return false;
            }

            _streamIds.Add(streamId, _soft.AddLast(streamId));
            if (!credited)
            {
                _uncredited.Add(streamId);
            }

            return true;
        }
    }

    /// <summary>Whether a new stream may take the id: a soft tombstone gives way (the peer is done with the old stream).</summary>
    public bool TryReuse(int streamId)
    {
        lock (_gate)
        {
            if (!_streamIds.TryGetValue(streamId, out var node))
            {
                return true;
            }

            return node.List == _soft && RemoveLocked(streamId);
        }
    }

    public void ThrowIfOverflowed()
    {
        lock (_gate)
        {
            ThrowIfOverflowedLocked();
        }
    }

    /// <summary>Consumes a frame for a tombstoned stream; <paramref name="uncredited"/> when no credit was ever granted for it.</summary>
    public bool TryConsumeItem(int streamId, Payload frame, out bool uncredited)
    {
        lock (_gate)
        {
            uncredited = _uncredited.Contains(streamId);
            if (!_streamIds.ContainsKey(streamId))
            {
                return false;
            }
        }

        frame.Dispose();
        return true;
    }

    public bool TryRemove(int streamId)
    {
        lock (_gate)
        {
            return RemoveLocked(streamId);
        }
    }

    public bool Contains(int streamId)
    {
        lock (_gate)
        {
            return _streamIds.ContainsKey(streamId);
        }
    }

    public void Remove(int streamId)
    {
        lock (_gate)
        {
            RemoveLocked(streamId);
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _streamIds.Clear();
            _order.Clear();
            _soft.Clear();
            _uncredited.Clear();
            _overflowed = false;
        }
    }

    private bool RemoveLocked(int streamId)
    {
        if (!_streamIds.Remove(streamId, out var node))
        {
            return false;
        }

        node.List!.Remove(node);
        _uncredited.Remove(streamId);
        if (_streamIds.Count < Capacity)
        {
            _overflowed = false;
        }

        return true;
    }

    private bool TryEvictSoftLocked() => _soft.First is { } oldest && RemoveLocked(oldest.Value);

    private void ThrowIfOverflowedLocked()
    {
        if (_overflowed && _streamIds.Count >= Capacity)
        {
            ThrowOverflow();
        }

        _overflowed = false;
    }

    private static void ThrowOverflow() =>
        throw new ServiceProtocolException(
            "Canceled inbound stream tombstone capacity was exceeded.");
}
