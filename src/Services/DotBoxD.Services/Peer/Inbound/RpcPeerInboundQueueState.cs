namespace DotBoxD.Services.Peer.Inbound;

internal sealed class RpcPeerInboundByteBudget
{
    private readonly long _maxInboundBytes;
    private readonly object _gate = new();
    private long _inFlightBytes;
    private bool _closed;
    private TaskCompletionSource<bool>? _available;

    public RpcPeerInboundByteBudget(long? maxInboundBytes) =>
        _maxInboundBytes = maxInboundBytes ?? long.MaxValue;

    public bool TryAdmit(long bytes)
    {
        if (_maxInboundBytes == long.MaxValue)
        {
            return true;
        }

        lock (_gate)
        {
            if (HasCapacity(bytes))
            {
                _inFlightBytes += bytes;
                return true;
            }

            return false;
        }
    }

    /// <summary>
    /// Waits for room for <paramref name="bytes"/> and reserves it. False, with nothing reserved, once the budget is
    /// closed: queue shutdown must end the wait even when the read loop's token is never cancelled (a remote-close
    /// teardown does not cancel it), or the loop stays parked until in-flight handlers release their bytes.
    /// </summary>
    public async ValueTask<bool> AdmitAsync(long bytes, CancellationToken ct)
    {
        if (_maxInboundBytes == long.MaxValue)
        {
            return true;
        }

        // The peer read loop is the only writer, so at most one waiter exists at a time.
        while (true)
        {
            Task wait;
            lock (_gate)
            {
                if (_closed)
                {
                    return false;
                }

                if (HasCapacity(bytes))
                {
                    _inFlightBytes += bytes;
                    return true;
                }

                _available ??= new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                wait = _available.Task;
            }

            await RpcTaskWaiter.WaitAsync(wait, ct).ConfigureAwait(false);
        }
    }

    /// <summary>Ends a parked <see cref="AdmitAsync"/> and makes later admissions fail.</summary>
    public void Close()
    {
        if (_maxInboundBytes == long.MaxValue)
        {
            return;
        }

        TaskCompletionSource<bool>? signal;
        lock (_gate)
        {
            _closed = true;
            signal = _available;
            _available = null;
        }

        signal?.TrySetResult(true);
    }

    public void Release(long bytes)
    {
        if (_maxInboundBytes == long.MaxValue)
        {
            return;
        }

        TaskCompletionSource<bool>? signal;
        lock (_gate)
        {
            _inFlightBytes -= bytes;
            signal = _available;
            _available = null;
        }

        signal?.TrySetResult(true);
    }

    private bool HasCapacity(long bytes) =>
        _inFlightBytes == 0 || _inFlightBytes + bytes <= _maxInboundBytes;
}

internal sealed class RpcPeerInboundInFlightTracker
{
    private TaskCompletionSource<bool>? _drained;
    private int _count;

    public void Add() => Interlocked.Increment(ref _count);

    public Task WaitAsync()
    {
        if (Volatile.Read(ref _count) == 0)
        {
            return Task.CompletedTask;
        }

        var signal = Volatile.Read(ref _drained);
        if (signal is null)
        {
            var created = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            signal = Interlocked.CompareExchange(ref _drained, created, null) ?? created;
        }

        if (Volatile.Read(ref _count) == 0)
        {
            signal.TrySetResult(true);
        }

        return signal.Task;
    }

    public void Complete()
    {
        if (Interlocked.Decrement(ref _count) == 0)
        {
            Volatile.Read(ref _drained)?.TrySetResult(true);
        }
    }
}
