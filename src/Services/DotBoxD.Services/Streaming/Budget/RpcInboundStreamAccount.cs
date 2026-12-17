using DotBoxD.Services.Streaming.Core;

namespace DotBoxD.Services.Streaming.Budget;

/// <summary>
/// One receiver's credit state in its peer's <see cref="RpcInboundStreamBudget"/>, and the receiver's handle on the
/// budget; every field is guarded by the owning budget's lock.
/// </summary>
internal sealed class RpcInboundStreamAccount(RpcInboundStreamBudget budget, RpcStreamReceiver receiver)
{
    public RpcStreamReceiver Receiver { get; } = receiver;
    public bool Activated { get; set; }
    public bool Released { get; set; }
    public bool Retired { get; set; }
    public bool Queued { get; set; }
    public bool Demanding { get; set; }
    public int Outstanding { get; set; }
    public int Wanted { get; set; }
    public int PendingGrant { get; set; }

    /// <summary>Bytes of admitted chunks not yet released: buffered, or held by the stream's reader.</summary>
    public long Admitted { get; set; }

    public void Activate() => budget.Activate(this);

    public void Demand() => budget.Demand(this);

    public RpcStreamChunkAdmission TryAdmitChunk(int bytes) => budget.TryAdmitChunk(this, bytes);

    public void ReleaseChunk(int bytes, bool returnCredit) => budget.ReleaseChunk(this, bytes, returnCredit);

    public void Release() => budget.Release(this);

    /// <summary>Releases everything the receiver still holds once its request has ended.</summary>
    public void Retire() => budget.Release(this, retire: true);
}
