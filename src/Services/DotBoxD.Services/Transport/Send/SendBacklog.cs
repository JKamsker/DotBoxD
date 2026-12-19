using DotBoxD.Services.Exceptions;

namespace DotBoxD.Services.Transport;

/// <summary>
/// Counts the sends a peer has started but not finished. A remote side that stops reading parks the write in
/// progress and every send queued behind it; past <c>limit</c> a new send is refused and <c>onExceeded</c> runs
/// once, so the owner can close the connection, which fails the parked sends and releases their frames.
/// </summary>
internal sealed class SendBacklog(int limit, Action? onExceeded)
{
    private int _pending;
    private int _reported;

    public bool TryEnter()
    {
        if (Interlocked.Increment(ref _pending) <= limit)
        {
            return true;
        }

        Interlocked.Decrement(ref _pending);
        if (Interlocked.Exchange(ref _reported, 1) == 0)
        {
            onExceeded?.Invoke();
        }

        return false;
    }

    public void Exit() => Interlocked.Decrement(ref _pending);

    public ServiceConnectionException Refused()
        => new($"Connection closed: more than {limit} frames were waiting to be written; the remote peer is not reading.");
}
