using DotBoxD.Services.Diagnostics;
using DotBoxD.Services.Exceptions;
using DotBoxD.Services.Protocol;

namespace DotBoxD.Services.Streaming.Core;

/// <summary>
/// Ending inbound streams whose request ended or never ran. A stream still open is tombstoned (softly, see
/// <see cref="RpcCanceledInboundStreams"/>) and its sender asked to stop, so data it already had credit for and its
/// terminal frame are consumed silently instead of arriving as protocol violations for an unknown stream id.
/// </summary>
internal sealed partial class RpcStreamManager
{
    /// <summary>
    /// Ends a request's stream: unregisters it if it is still the registered receiver for its id, aborts it, and
    /// returns everything it holds against the byte budget. True when the stream was still open: it is tombstoned
    /// and the caller must send its StreamCancel (<see cref="SendCancelsAsync"/>).
    /// </summary>
    internal bool RetireInbound(RpcStreamReceiver receiver) =>
        receiver.Retire(NoLongerActive(receiver.Handle.StreamId));

    /// <summary>
    /// Tombstones the streams declared by a request whose service did not resolve (never registered, never
    /// credited) and asks their senders to stop. Awaited before the request is answered, while the caller still
    /// tracks its senders, so each one replies with the terminal frame that clears its tombstone. An empty or failing
    /// source's terminal frame is consumed silently; stream data is still a violation, since none was ever credited.
    /// </summary>
    internal Task CancelUnresolvedInboundAsync(RpcStreamHandle[] handles, CancellationToken ct)
    {
        List<int>? canceled = null;
        lock (InboundGate)
        {
            foreach (var handle in handles)
            {
                // An id still registered belongs to another request's stream; leave it to that stream.
                if (!_receivers.ContainsKey(handle.StreamId) &&
                    _canceledInbound.TryAddSoft(handle.StreamId, credited: false))
                {
                    (canceled ??= new List<int>(handles.Length)).Add(handle.StreamId);
                }
            }
        }

        return canceled is null ? Task.CompletedTask : SendCancelsAsync(canceled, ct);
    }

    /// <summary>
    /// Turns down a response's stream this side will not read: its call was given up, or no more streams fit. Never
    /// credited, so only its terminal frame may still arrive; a soft tombstone consumes that one, and StreamCancel stops
    /// its sender, which would otherwise wait for credit until the connection closes. False when the remote was not
    /// allowed to open the stream at all: its handle is invalid or its id is still in use.
    /// </summary>
    internal bool RefuseInbound(RpcStreamHandle handle)
    {
        if (!RpcStreamValidation.TryValidateInboundHandles([handle], out _))
        {
            return false;
        }

        lock (InboundGate)
        {
            if (_receivers.ContainsKey(handle.StreamId) ||
                !_canceledInbound.TryAddSoft(handle.StreamId, credited: false))
            {
                return false;
            }
        }

        SendCancelInBackground(handle.StreamId);
        return true;
    }

    /// <summary>Sends StreamCancel for each stream in order; best effort, as a lost cancel only leaves a soft tombstone.</summary>
    internal async Task SendCancelsAsync(List<int> streamIds, CancellationToken ct)
    {
        foreach (var streamId in streamIds)
        {
            try
            {
                await SendCancelAsync(streamId, ct).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                RpcDiagnostics.Report("Stream cancel notification failed", ex);
            }
        }
    }

    internal static ServiceConnectionException NoLongerActive(int streamId) =>
        new($"Stream '{streamId}' is no longer active.");

    private void AbortInbound(int streamId)
    {
        if (_receivers.TryRemove(streamId, out var receiver))
        {
            receiver.Abort(NoLongerActive(streamId), retire: true);
        }
    }
}
