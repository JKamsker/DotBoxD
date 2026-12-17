using System.IO.Pipelines;
using DotBoxD.Services.Diagnostics;
using DotBoxD.Services.Streaming.Core;

namespace DotBoxD.Services.Streaming.Remote;

/// <summary>
/// The inbound streams one request declared, and the pipe pumps its handler started over them. Handlers need not
/// dispose stream arguments (generated dispatchers do not), so when the request ends <see cref="RetireAsync"/> ends
/// them all: each receiver is aborted and returns everything it holds against the peer's stream byte budget, a stream
/// still open is tombstoned and its sender asked to stop (so data it already had credit for, and its terminal frame,
/// are not protocol violations), and pipe pumps parked on a pipe nobody reads are woken so they finish.
/// <see cref="Stream"/> readers are not disposed: a handler may have handed one to work that outlives the call, and
/// disposing it would free the chunk such a read may be copying from. Its aborted receiver fails further reads, and
/// the chunk it holds was already returned to the budget.
/// </summary>
internal sealed class RpcRequestInboundStreams
{
    private readonly RpcStreamManager _manager;
    private readonly RpcStreamReceiver[] _receivers;
    private readonly object _gate = new();
    private List<PipeWriter>? _pumps;
    private bool _retired;

    public RpcRequestInboundStreams(RpcStreamManager manager, RpcStreamReceiver[] receivers)
    {
        _manager = manager;
        _receivers = receivers;
    }

    /// <summary>Tracks the writer of a pipe pump started over one of the request's streams.</summary>
    public void Track(PipeWriter pump)
    {
        lock (_gate)
        {
            if (!_retired)
            {
                (_pumps ??= new List<PipeWriter>()).Add(pump);
                return;
            }
        }

        Wake(pump);
    }

    /// <summary>
    /// Ends the request's streams, awaiting the StreamCancel of each stream still open. The server awaits this before
    /// answering, because a caller stops tracking its senders once answered and could no longer acknowledge a cancel.
    /// </summary>
    public Task RetireAsync(CancellationToken ct) =>
        RetireCore() is { } canceled ? _manager.SendCancelsAsync(canceled, ct) : Task.CompletedTask;

    /// <summary>Ends the request's streams, sending the StreamCancel of each stream still open in the background.</summary>
    public void Retire()
    {
        if (RetireCore() is { } canceled)
        {
            _ = _manager.SendCancelsAsync(canceled, CancellationToken.None);
        }
    }

    private List<int>? RetireCore()
    {
        List<PipeWriter>? pumps;
        lock (_gate)
        {
            if (_retired)
            {
                return null;
            }

            _retired = true;
            pumps = _pumps;
            _pumps = null;
        }

        // Receivers first, so a woken pump sees an aborted stream rather than cancelling a live one.
        List<int>? canceled = null;
        foreach (var receiver in _receivers)
        {
            if (_manager.RetireInbound(receiver))
            {
                (canceled ??= new List<int>(_receivers.Length)).Add(receiver.Handle.StreamId);
            }
        }

        if (pumps is not null)
        {
            foreach (var pump in pumps)
            {
                Wake(pump);
            }
        }

        return canceled;
    }

    private static void Wake(PipeWriter pump)
    {
        try
        {
            pump.CancelPendingFlush();
        }
        catch (Exception ex)
        {
            RpcDiagnostics.Report("Ending a request's stream reader failed", ex);
        }
    }
}
