using DotBoxD.Services.Protocol;
using DotBoxD.Services.Streaming.Core;

namespace DotBoxD.Services.Streaming.Budget;

/// <summary>
/// Per-peer bound on inbound stream memory (<see cref="Peer.RpcPeerOptions.MaxInboundStreamBufferedBytes"/>).
/// Stream credit counts chunks, not bytes, and a granted credit cannot be revoked, so every credit reserves a
/// maximum-size frame until its chunk arrives; the chunk's actual size then stays reserved until it is consumed or
/// its request ends (<see cref="Release"/>). Over the bound, credit is withheld rather than data dropped:
/// <list type="bullet">
/// <item>Read-ahead (filling a claimed stream's window ahead of its reader) only while the reservation stays within
/// the bound, round-robin, with streams that hold no credit ahead of streams asking for more. Read-ahead credit and
/// the chunks it admitted therefore never exceed the bound.</item>
/// <item>Demand (a reader waits on an empty stream that has no credit in flight, holding no chunk) up to a hard
/// ceiling of the bound plus one frame per stream the peer may have open. Idle senders cannot starve a reader: they
/// hold at most the read-ahead (the bound) plus one demand frame per other open stream, which leaves the waiting
/// reader its frame under the ceiling. Only readers in this process holding chunks of streams that already
/// completed can fill the rest, and they release them when they read on or their request ends.</item>
/// </list>
/// </summary>
internal sealed class RpcInboundStreamBudget
{
    internal const long CreditReservation = MessageFramer.MaxMessageSize;

    private readonly object _gate = new();
    // Linked lists of the accounts' own nodes: a released account is unlinked at once, so streams that come and go
    // while read-ahead is exhausted cannot pile up in a queue that only drains as read-ahead resumes.
    private readonly LinkedList<RpcInboundStreamAccount> _demand = new();
    private readonly LinkedList<RpcInboundStreamAccount> _starved = new();
    private readonly LinkedList<RpcInboundStreamAccount> _waiting = new();
    private readonly long _limit;
    private readonly long _demandLimit;
    private long _reserved;

    public RpcInboundStreamBudget(long limit, int maxStreams)
    {
        if (limit <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(limit), limit, "The inbound stream byte bound must be positive.");
        }

        _limit = limit;
        _demandLimit = CeilingFor(limit, maxStreams) - CreditReservation;
    }

    /// <summary>The most this budget ever reserves: the bound plus one maximum-size frame per open stream (saturating).</summary>
    internal static long CeilingFor(long limit, int maxStreams)
    {
        var frames = maxStreams * CreditReservation;
        return limit > long.MaxValue - frames ? long.MaxValue : limit + frames;
    }

    internal long ReservedBytes
    {
        get
        {
            lock (_gate)
            {
                return _reserved;
            }
        }
    }

    internal int QueuedAccountCount
    {
        get
        {
            lock (_gate)
            {
                return _demand.Count + _starved.Count + _waiting.Count;
            }
        }
    }

    public RpcInboundStreamAccount CreateAccount(RpcStreamReceiver receiver) => new(this, receiver);

    /// <summary>Starts granting the receiver's credit window; idempotent and a no-op once released.</summary>
    public void Activate(RpcInboundStreamAccount account)
    {
        List<RpcInboundStreamAccount>? grants;
        lock (_gate)
        {
            if (account.Activated || account.Released)
            {
                return;
            }

            account.Activated = true;
            account.Wanted = RpcStreamManager.WindowSize;
            EnqueueLocked(account);
            grants = PumpLocked();
        }

        SendGrants(grants);
    }

    /// <summary>Records that the receiver's reader is waiting on an empty stream; a no-op while credit is in flight.</summary>
    public void Demand(RpcInboundStreamAccount account)
    {
        List<RpcInboundStreamAccount>? grants;
        lock (_gate)
        {
            if (!account.Activated || account.Released || account.Outstanding > 0 || account.Demanding)
            {
                return;
            }

            _demand.AddLast(account.DemandNode);
            grants = PumpLocked();
        }

        SendGrants(grants);
    }

    /// <summary>Converts one granted credit into an admitted chunk of <paramref name="bytes"/>.</summary>
    public RpcStreamChunkAdmission TryAdmitChunk(RpcInboundStreamAccount account, int bytes)
    {
        List<RpcInboundStreamAccount>? grants;
        lock (_gate)
        {
            if (account.Released)
            {
                return RpcStreamChunkAdmission.Released;
            }

            if (account.Outstanding == 0)
            {
                return RpcStreamChunkAdmission.NoCredit;
            }

            account.Outstanding--;
            account.Admitted += bytes;
            _reserved -= CreditReservation - bytes;
            grants = PumpLocked();
        }

        SendGrants(grants);
        return RpcStreamChunkAdmission.Admitted;
    }

    /// <summary>Releases an admitted chunk and, when it was consumed, asks for its credit back; a no-op once retired.</summary>
    public void ReleaseChunk(RpcInboundStreamAccount account, int bytes, bool returnCredit)
    {
        List<RpcInboundStreamAccount>? grants;
        lock (_gate)
        {
            if (account.Retired)
            {
                return;
            }

            account.Admitted -= bytes;
            _reserved -= bytes;
            if (returnCredit && account.Activated && !account.Released)
            {
                account.Wanted++;
                EnqueueLocked(account);
            }

            grants = PumpLocked();
        }

        SendGrants(grants);
    }

    /// <summary>
    /// Returns every unused credit of a completed receiver. Its admitted chunks stay reserved (a completed stream may
    /// still have unread data) unless <paramref name="retire"/>: its request has ended, so chunks a reader abandoned
    /// (a partly read stream, a pipe pump parked on a full pipe) are returned too, and disposing them later is a no-op.
    /// </summary>
    public void Release(RpcInboundStreamAccount account, bool retire = false)
    {
        List<RpcInboundStreamAccount>? grants;
        lock (_gate)
        {
            if (account.Retired || (account.Released && !retire))
            {
                return;
            }

            if (!account.Released)
            {
                account.Released = true;
                account.QueueNode.List?.Remove(account.QueueNode);
                account.DemandNode.List?.Remove(account.DemandNode);
                _reserved -= account.Outstanding * CreditReservation;
                account.Outstanding = 0;
                account.Wanted = 0;
            }

            if (retire)
            {
                account.Retired = true;
                _reserved -= account.Admitted;
                account.Admitted = 0;
            }

            grants = PumpLocked();
        }

        SendGrants(grants);
    }

    private void EnqueueLocked(RpcInboundStreamAccount account)
    {
        if (account.Queued || account.Wanted == 0)
        {
            return;
        }

        (account.Outstanding == 0 ? _starved : _waiting).AddLast(account.QueueNode);
    }

    private List<RpcInboundStreamAccount>? PumpLocked()
    {
        List<RpcInboundStreamAccount>? grants = null;
        while (TryServeDemandLocked(ref grants) || TryServeReadAheadLocked(ref grants))
        {
            // Each pass serves one queued stream; stop once neither kind of grant can be made.
        }

        return grants;
    }

    // A reader waiting on an empty stream with no credit in flight is served up to the hard ceiling.
    private bool TryServeDemandLocked(ref List<RpcInboundStreamAccount>? grants)
    {
        if (_demand.Count == 0 || _reserved > _demandLimit)
        {
            return false;
        }

        var waiting = _demand.First!.Value;
        _demand.RemoveFirst();
        if (!waiting.Released && waiting.Outstanding == 0 && waiting.Wanted > 0)
        {
            GrantLocked(waiting, ref grants);
        }

        return true;
    }

    // Read-ahead only while a whole maximum-size frame still fits; streams holding no credit go first.
    private bool TryServeReadAheadLocked(ref List<RpcInboundStreamAccount>? grants)
    {
        if (_starved.Count + _waiting.Count == 0 || _reserved > _limit - CreditReservation)
        {
            return false;
        }

        var queue = _starved.Count > 0 ? _starved : _waiting;
        var account = queue.First!.Value;
        queue.RemoveFirst();
        if (!account.Released && account.Wanted > 0)
        {
            GrantLocked(account, ref grants);
        }

        return true;
    }

    private void GrantLocked(RpcInboundStreamAccount account, ref List<RpcInboundStreamAccount>? grants)
    {
        account.Wanted--;
        account.Outstanding++;
        _reserved += CreditReservation;
        if (account.PendingGrant++ == 0)
        {
            (grants ??= new List<RpcInboundStreamAccount>()).Add(account);
        }

        EnqueueLocked(account);
    }

    private void SendGrants(List<RpcInboundStreamAccount>? grants)
    {
        if (grants is null)
        {
            return;
        }

        foreach (var account in grants)
        {
            int count;
            lock (_gate)
            {
                count = account.PendingGrant;
                account.PendingGrant = 0;
            }

            if (count > 0)
            {
                account.Receiver.SendGrantedCredit(count);
            }
        }
    }
}
