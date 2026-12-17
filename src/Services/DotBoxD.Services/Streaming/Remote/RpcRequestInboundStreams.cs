using System.IO.Pipelines;
using DotBoxD.Services.Diagnostics;
using DotBoxD.Services.Streaming.Core;

namespace DotBoxD.Services.Streaming.Remote;

/// <summary>
/// The inbound streams one request declared, and the readers its handler opened over them. Handlers need not dispose
/// stream arguments (generated dispatchers do not), so when the request ends <see cref="Retire"/> ends them all: each
/// receiver is aborted and returns everything it holds against the peer's stream byte budget, pipe pumps parked on a
/// pipe nobody reads are woken so they finish, and streams are disposed so a chunk a partial read left behind is freed.
/// </summary>
internal sealed class RpcRequestInboundStreams
{
    private readonly RpcStreamManager _manager;
    private readonly RpcStreamReceiver[] _receivers;
    private readonly object _gate = new();
    private List<object>? _readers;
    private bool _retired;

    public RpcRequestInboundStreams(RpcStreamManager manager, RpcStreamReceiver[] receivers)
    {
        _manager = manager;
        _receivers = receivers;
    }

    /// <summary>Tracks a reader opened over one of the request's streams: a <see cref="Stream"/> or a pump's <see cref="PipeWriter"/>.</summary>
    public void Track(object reader)
    {
        lock (_gate)
        {
            if (!_retired)
            {
                (_readers ??= new List<object>()).Add(reader);
                return;
            }
        }

        End(reader);
    }

    public void Retire()
    {
        List<object>? readers;
        lock (_gate)
        {
            if (_retired)
            {
                return;
            }

            _retired = true;
            readers = _readers;
            _readers = null;
        }

        // Receivers first, so a woken reader sees an aborted stream rather than cancelling a live one.
        foreach (var receiver in _receivers)
        {
            _manager.RetireInbound(receiver);
        }

        if (readers is null)
        {
            return;
        }

        foreach (var reader in readers)
        {
            End(reader);
        }
    }

    private static void End(object reader)
    {
        try
        {
            switch (reader)
            {
                case PipeWriter pump:
                    pump.CancelPendingFlush();
                    break;
                case Stream stream:
                    stream.Dispose();
                    break;
            }
        }
        catch (Exception ex)
        {
            RpcDiagnostics.Report("Ending a request's stream reader failed", ex);
        }
    }
}
