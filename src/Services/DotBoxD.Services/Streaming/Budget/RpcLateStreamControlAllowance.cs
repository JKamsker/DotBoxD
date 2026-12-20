using DotBoxD.Services.Streaming.Core;

namespace DotBoxD.Services.Streaming.Budget;

/// <summary>
/// How many credit or cancel frames naming an outbound stream this side no longer knows are taken as late rather than
/// as protocol violations. A well-behaved remote can still send a few for a stream after this side ended it: credit it
/// returned before the stream's terminal frame reached it (never more frames than the credit window) and one cancel.
/// Each ended outbound stream therefore adds <see cref="PerEndedStream"/> to the allowance, up to <see cref="Max"/>; an
/// unknown-id frame past it counts toward <see cref="Peer.RpcPeerOptions.MaxProtocolErrorsPerSecond"/>. A flood of such
/// frames is thus bounded by the streams this side actually ran with the remote, not free.
/// </summary>
internal sealed class RpcLateStreamControlAllowance
{
    internal const int PerEndedStream = RpcStreamManager.WindowSize + 1;

    // Generous enough that streams ending together never exhaust it, small enough that it cannot be banked without bound.
    internal const int Max = 1024 * PerEndedStream;

    private int _available;

    /// <summary>Called when an outbound stream (or a reservation the remote may have seen) ends.</summary>
    public void Grant()
    {
        while (true)
        {
            var current = Volatile.Read(ref _available);
            var next = Math.Min(Max, current + PerEndedStream);
            if (next == current || Interlocked.CompareExchange(ref _available, next, current) == current)
            {
                return;
            }
        }
    }

    /// <summary>Takes one unknown-id control frame as late; false when the allowance is spent.</summary>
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
