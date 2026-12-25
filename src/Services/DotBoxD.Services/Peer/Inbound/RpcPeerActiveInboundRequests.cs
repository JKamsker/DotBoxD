namespace DotBoxD.Services.Peer.Inbound;

internal sealed class RpcPeerActiveInboundRequests
{
    private readonly object _gate = new();
    private readonly Dictionary<int, CancellationTokenSource?> _requests = new();
    private readonly RpcLateFrameAllowance _lateCancels = new(perGrant: 1, max: 4096);

    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _requests.Count;
            }
        }
    }

    public bool TryAdd(int messageId, CancellationTokenSource? requestCts)
    {
        lock (_gate)
        {
            return _requests.TryAdd(messageId, requestCts);
        }
    }

    public bool TryGet(int messageId, out CancellationTokenSource? requestCts)
    {
        lock (_gate)
        {
            return _requests.TryGetValue(messageId, out requestCts);
        }
    }

    /// <summary>
    /// Cancels a tracked request. Returns <see langword="false"/> when no request has that id and the cancel cannot
    /// have crossed the end of one either.
    /// </summary>
    public bool Cancel(int messageId)
    {
        if (!TryGet(messageId, out var requestCts))
        {
            return _lateCancels.TryConsume();
        }

        if (requestCts is not null)
        {
            SafeCancel(requestCts);
        }

        return true;
    }

    public CancellationTokenSource[] Snapshot()
    {
        lock (_gate)
        {
            if (_requests.Count == 0)
            {
                return Array.Empty<CancellationTokenSource>();
            }

            var snapshot = new List<CancellationTokenSource>(_requests.Count);
            foreach (var requestCts in _requests.Values)
            {
                if (requestCts is not null)
                {
                    snapshot.Add(requestCts);
                }
            }

            return snapshot.Count == 0 ? Array.Empty<CancellationTokenSource>() : snapshot.ToArray();
        }
    }

    public void CancelAll()
    {
        foreach (var requestCts in Snapshot())
        {
            SafeCancel(requestCts);
        }
    }

    public void Remove(int messageId, CancellationTokenSource? requestCts)
    {
        lock (_gate)
        {
            if (_requests.TryGetValue(messageId, out var current) &&
                ReferenceEquals(current, requestCts))
            {
                _requests.Remove(messageId);
                _lateCancels.Grant();
            }
        }
    }

    private static void SafeCancel(CancellationTokenSource cts)
    {
        try
        {
            cts.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // The request completed while the connection was closing.
        }
    }
}
