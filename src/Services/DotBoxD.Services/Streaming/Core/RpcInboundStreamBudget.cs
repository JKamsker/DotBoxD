using DotBoxD.Services.Protocol;

namespace DotBoxD.Services.Streaming.Core;

/// <summary>
/// Per-peer bound on inbound stream memory (<see cref="Peer.RpcPeerOptions.MaxInboundStreamBufferedBytes"/>).
/// Stream credit counts chunks, not bytes, and a granted credit cannot be revoked, so every credit reserves a
/// maximum-size frame until its chunk arrives; the chunk's actual size then stays reserved until it is consumed.
/// Over the bound, credit is withheld rather than data dropped. Two kinds of grant keep that both bounded and live:
/// <list type="bullet">
/// <item>Prefetch (filling a claimed stream's window ahead of its reader) only while the reservation stays within
/// the bound, round-robin, with streams that hold no credit ahead of streams asking for more.</item>
/// <item>Demand (a reader is waiting on an empty stream that has no credit in flight) first, and also while the
/// reservation is at or under the bound even if one more frame does not fit. That one-frame overdraft is what keeps
/// a handler reading its streams one after another from deadlocking on data buffered for a stream it reads later,
/// and it caps the reservation at the bound plus one maximum-size frame.</item>
/// </list>
/// </summary>
internal sealed class RpcInboundStreamBudget
{
    internal const long CreditReservation = MessageFramer.MaxMessageSize;

    private readonly object _gate = new();
    private readonly Queue<Account> _demand = new();
    private readonly Queue<Account> _starved = new();
    private readonly Queue<Account> _waiting = new();
    private readonly long _limit;
    private long _reserved;

    public RpcInboundStreamBudget(long limit)
    {
        if (limit <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(limit), limit, "The inbound stream byte bound must be positive.");
        }

        _limit = limit;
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

    public Account CreateAccount(RpcStreamReceiver receiver) => new(this, receiver);

    /// <summary>Starts granting the receiver's credit window; idempotent and a no-op once released.</summary>
    public void Activate(Account account)
    {
        List<Account>? grants;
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
    public void Demand(Account account)
    {
        List<Account>? grants;
        lock (_gate)
        {
            if (!account.Activated || account.Released || account.Outstanding > 0 || account.Demanding)
            {
                return;
            }

            account.Demanding = true;
            _demand.Enqueue(account);
            grants = PumpLocked();
        }

        SendGrants(grants);
    }

    /// <summary>Converts one granted credit into an admitted chunk of <paramref name="bytes"/>.</summary>
    public RpcStreamChunkAdmission TryAdmitChunk(Account account, int bytes)
    {
        List<Account>? grants;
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
            _reserved -= CreditReservation - bytes;
            grants = PumpLocked();
        }

        SendGrants(grants);
        return RpcStreamChunkAdmission.Admitted;
    }

    /// <summary>Releases an admitted chunk and, when it was consumed, asks for its credit back.</summary>
    public void ReleaseChunk(Account account, int bytes, bool returnCredit)
    {
        List<Account>? grants;
        lock (_gate)
        {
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

    /// <summary>Returns every unused credit reservation of a completed receiver; chunks release on dispose.</summary>
    public void Release(Account account)
    {
        List<Account>? grants;
        lock (_gate)
        {
            if (account.Released)
            {
                return;
            }

            account.Released = true;
            _reserved -= account.Outstanding * CreditReservation;
            account.Outstanding = 0;
            account.Wanted = 0;
            grants = PumpLocked();
        }

        SendGrants(grants);
    }

    private void EnqueueLocked(Account account)
    {
        if (account.Queued || account.Wanted == 0)
        {
            return;
        }

        account.Queued = true;
        (account.Outstanding == 0 ? _starved : _waiting).Enqueue(account);
    }

    private List<Account>? PumpLocked()
    {
        List<Account>? grants = null;
        while (TryServeDemandLocked(ref grants) || TryServeReadAheadLocked(ref grants))
        {
            // Each pass serves one queued stream; stop once neither kind of grant can be made.
        }

        return grants;
    }

    // A reader waiting on an empty stream with no credit in flight may overdraw by one frame while within the bound.
    private bool TryServeDemandLocked(ref List<Account>? grants)
    {
        if (_demand.Count == 0 || _reserved > _limit)
        {
            return false;
        }

        var waiting = _demand.Dequeue();
        waiting.Demanding = false;
        if (!waiting.Released && waiting.Outstanding == 0 && waiting.Wanted > 0)
        {
            GrantLocked(waiting, ref grants);
        }

        return true;
    }

    // Read-ahead only while a whole maximum-size frame still fits; streams holding no credit go first.
    private bool TryServeReadAheadLocked(ref List<Account>? grants)
    {
        if (_starved.Count + _waiting.Count == 0 || _reserved > _limit - CreditReservation)
        {
            return false;
        }

        var account = _starved.Count > 0 ? _starved.Dequeue() : _waiting.Dequeue();
        account.Queued = false;
        if (!account.Released && account.Wanted > 0)
        {
            GrantLocked(account, ref grants);
        }

        return true;
    }

    private void GrantLocked(Account account, ref List<Account>? grants)
    {
        account.Wanted--;
        account.Outstanding++;
        _reserved += CreditReservation;
        if (account.PendingGrant++ == 0)
        {
            (grants ??= new List<Account>()).Add(account);
        }

        EnqueueLocked(account);
    }

    private void SendGrants(List<Account>? grants)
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

    /// <summary>
    /// One receiver's credit state, and the receiver's handle on the budget; every field is guarded by the owning
    /// budget's lock.
    /// </summary>
    internal sealed class Account(RpcInboundStreamBudget budget, RpcStreamReceiver receiver)
    {
        public RpcStreamReceiver Receiver { get; } = receiver;
        public bool Activated { get; set; }
        public bool Released { get; set; }
        public bool Queued { get; set; }
        public bool Demanding { get; set; }
        public int Outstanding { get; set; }
        public int Wanted { get; set; }
        public int PendingGrant { get; set; }

        public void Activate() => budget.Activate(this);

        public void Demand() => budget.Demand(this);

        public RpcStreamChunkAdmission TryAdmitChunk(int bytes) => budget.TryAdmitChunk(this, bytes);

        public void ReleaseChunk(int bytes, bool returnCredit) => budget.ReleaseChunk(this, bytes, returnCredit);

        public void Release() => budget.Release(this);
    }
}

internal enum RpcStreamChunkAdmission
{
    Admitted,
    Released,
    NoCredit,
}
