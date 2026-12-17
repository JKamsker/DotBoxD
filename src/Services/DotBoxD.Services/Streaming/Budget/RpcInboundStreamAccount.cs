using DotBoxD.Services.Streaming.Core;

namespace DotBoxD.Services.Streaming.Budget;

/// <summary>
/// One receiver's credit state in its peer's <see cref="RpcInboundStreamBudget"/>, and the receiver's handle on the
/// budget; every field is guarded by the owning budget's lock.
/// </summary>
internal sealed class RpcInboundStreamAccount
{
    private readonly RpcInboundStreamBudget _budget;

    public RpcInboundStreamAccount(RpcInboundStreamBudget budget, RpcStreamReceiver receiver)
    {
        _budget = budget;
        Receiver = receiver;
        QueueNode = new LinkedListNode<RpcInboundStreamAccount>(this);
        DemandNode = new LinkedListNode<RpcInboundStreamAccount>(this);
    }

    public RpcStreamReceiver Receiver { get; }

    /// <summary>This account's entry in a read-ahead queue: in a list only while queued, so release unlinks it in O(1).</summary>
    public LinkedListNode<RpcInboundStreamAccount> QueueNode { get; }

    /// <summary>This account's entry in the demand queue: in the list only while its reader waits for credit.</summary>
    public LinkedListNode<RpcInboundStreamAccount> DemandNode { get; }

    public bool Activated { get; set; }
    public bool Released { get; set; }
    public bool Retired { get; set; }
    public bool Queued => QueueNode.List is not null;
    public bool Demanding => DemandNode.List is not null;
    public int Outstanding { get; set; }
    public int Wanted { get; set; }
    public int PendingGrant { get; set; }

    /// <summary>Bytes of admitted chunks not yet released: buffered, or held by the stream's reader.</summary>
    public long Admitted { get; set; }

    public void Activate() => _budget.Activate(this);

    public void Demand() => _budget.Demand(this);

    public RpcStreamChunkAdmission TryAdmitChunk(int bytes) => _budget.TryAdmitChunk(this, bytes);

    public void ReleaseChunk(int bytes, bool returnCredit) => _budget.ReleaseChunk(this, bytes, returnCredit);

    public void Release() => _budget.Release(this);

    /// <summary>Releases everything the receiver still holds once its request has ended.</summary>
    public void Retire() => _budget.Release(this, retire: true);
}
