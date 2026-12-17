using DotBoxD.Services.Streaming.Core;

namespace DotBoxD.Services.Streaming.Frames;

internal sealed class RpcStreamChunk : IDisposable
{
    private readonly int _accountedBytes;
    private RpcStreamReceiver? _owner;
    private DotBoxD.Services.Buffers.Payload? _frame;

    public RpcStreamChunk(
        RpcStreamReceiver owner,
        DotBoxD.Services.Buffers.Payload frame,
        ReadOnlyMemory<byte> payload,
        int accountedBytes = 0)
    {
        _owner = owner;
        _frame = frame;
        _accountedBytes = accountedBytes;
        Payload = payload;
    }

    public ReadOnlyMemory<byte> Payload { get; }

    public void Dispose() => DisposeCore(releaseCredit: true);

    public void DisposeWithoutCredit() => DisposeCore(releaseCredit: false);

    private void DisposeCore(bool releaseCredit)
    {
        if (Interlocked.Exchange(ref _frame, null) is { } frame)
        {
            // The frame claimant owns cleanup, the sole right to return credit, and the release of the
            // bytes this chunk holds against the peer's inbound stream budget.
            var owner = _owner!;
            _owner = null;
            frame.Dispose();
            owner.ReleaseChunk(_accountedBytes, releaseCredit);
        }
    }
}
