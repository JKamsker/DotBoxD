namespace DotBoxD.Services.Peer.Inbound;

/// <summary>
/// How many frames naming a call or stream this side no longer knows are taken as late rather than as protocol
/// violations. A well-behaved remote can still send a few after this side ended the exchange, because they cross on
/// the wire. Each exchange that really ended therefore adds <paramref name="perGrant"/>, up to <paramref name="max"/>;
/// a frame past the allowance counts toward <see cref="RpcPeerOptions.MaxProtocolErrorsPerSecond"/>. A flood of such
/// frames is thus bounded by what this side actually ran with the remote, not free.
/// </summary>
internal sealed class RpcLateFrameAllowance(int perGrant, int max)
{
    private int _available;

    /// <summary>Called when an exchange the remote may still send frames for ends.</summary>
    public void Grant()
    {
        while (true)
        {
            var current = Volatile.Read(ref _available);
            var next = Math.Min(max, current + perGrant);
            if (next == current || Interlocked.CompareExchange(ref _available, next, current) == current)
            {
                return;
            }
        }
    }

    /// <summary>Takes one unknown-id frame as late; false when the allowance is spent.</summary>
    public bool TryConsume()
    {
        while (true)
        {
            var current = Volatile.Read(ref _available);
            if (current == 0)
            {
                return false;
            }

            if (Interlocked.CompareExchange(ref _available, current - 1, current) == current)
            {
                return true;
            }
        }
    }
}
