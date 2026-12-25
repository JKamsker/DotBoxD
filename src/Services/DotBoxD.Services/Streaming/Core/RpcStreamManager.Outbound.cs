using DotBoxD.Services.Buffers;
using DotBoxD.Services.Exceptions;
using DotBoxD.Services.Peer;
using DotBoxD.Services.Protocol;
using DotBoxD.Services.Streaming.Frames;

namespace DotBoxD.Services.Streaming.Core;

internal sealed partial class RpcStreamManager
{
    internal RpcStreamHandle ReserveOutbound(RpcStreamKind kind)
    {
        RpcStreamValidation.ValidateKind(kind);
        while (true)
        {
            var streamId = RpcStreamIdSequence.Next(ref _outboundStreamIdCounter);
            if (_senders.ContainsKey(streamId))
            {
                continue;
            }

            if (_reservedOutbound.TryAdd(streamId, 0))
            {
                return new RpcStreamHandle(streamId, kind);
            }
        }
    }

    internal void ReserveOutbound(int streamId)
    {
        RpcStreamValidation.ValidateStreamId(streamId);
        if (_senders.ContainsKey(streamId) || !_reservedOutbound.TryAdd(streamId, 0))
        {
            throw new ServiceProtocolException($"Duplicate outbound stream id '{streamId}'.");
        }
    }

    internal void ReleaseOutboundReservation(int streamId)
    {
        if (_reservedOutbound.TryRemove(streamId, out _))
        {
            _pendingCredits.TryRemove(streamId, out _);
            _canceledOutbound.TryRemove(streamId, out _);
            _lateControl.Grant();
        }
    }

    internal void ReleaseOutboundReservations(RpcStreamAttachment[]? attachments)
        => ReleaseOutboundReservations(RpcStreamAttachmentSet.FromArray(attachments));

    internal void ReleaseOutboundReservations(RpcStreamAttachmentSet attachments)
    {
        for (var i = 0; i < attachments.Count; i++)
        {
            if (attachments.GetAt(i) is { } attachment)
            {
                ReleaseOutboundReservation(attachment.Handle.StreamId);
            }
        }
    }

    public RpcOutboundStreamSet RegisterOutbound(RpcStreamAttachment[]? attachments, CancellationToken ct)
        => RegisterOutbound(RpcStreamAttachmentSet.FromArray(attachments), ct);

    internal RpcOutboundStreamSet RegisterOutbound(RpcStreamAttachmentSet attachments, CancellationToken ct)
    {
        if (attachments.IsEmpty)
        {
            return RpcOutboundStreamSet.Empty;
        }

        return attachments.IsSingle
            ? RegisterOutbound(attachments.Single, ct)
            : RegisterOutboundMany(attachments.Many, ct);
    }

    private RpcOutboundStreamSet RegisterOutboundMany(RpcStreamAttachment[] attachments, CancellationToken ct)
    {
        var rows = new (RpcStreamAttachment Attachment, RpcStreamSendState State)[attachments.Length];
        var added = new RpcStreamSendState[attachments.Length];
        var claimed = new RpcStreamAttachment[attachments.Length];
        var addedCount = 0;
        var claimedCount = 0;
        try
        {
            RpcStreamValidation.ValidateOutboundAttachments(attachments);
            ct.ThrowIfCancellationRequested();
            for (var i = 0; i < attachments.Length; i++)
            {
                if (!attachments[i].TryClaimOutboundRegistration())
                {
                    throw new ServiceProtocolException("Outbound stream attachment is already registered.");
                }
                claimed[claimedCount++] = attachments[i];
                attachments[i].ThrowIfOwnedSourceDisposed();
                var state = new RpcStreamSendState(attachments[i].Handle.StreamId, ct);
                if (!_senders.TryAdd(state.StreamId, state))
                {
                    state.Dispose();
                    throw new ServiceProtocolException($"Duplicate outbound stream id '{attachments[i].Handle.StreamId}'.");
                }
                added[addedCount++] = state;
                CompleteOutboundRegistration(state);
                rows[i] = (attachments[i], state);
            }
            return new RpcOutboundStreamSet(this, _serializer, rows);
        }
        catch
        {
            for (var i = 0; i < addedCount; i++)
            {
                RemoveOutbound(added[i]);
            }
            for (var i = 0; i < claimedCount; i++)
            {
                claimed[i].ReleaseOutboundRegistration();
            }
            foreach (var attachment in attachments)
            {
                if (attachment is not null)
                {
                    ReleaseOutboundReservation(attachment.Handle.StreamId);
                }
            }

            throw;
        }
    }

    public RpcOutboundStreamSet RegisterOutbound(
        RpcStreamAttachment attachment,
        CancellationToken ct,
        RpcGrantExpiry? grantExpiry = null)
    {
        RpcStreamValidation.ValidateOutboundAttachment(attachment);
        var rows = new (RpcStreamAttachment Attachment, RpcStreamSendState State)[1];
        RpcStreamSendState? state = null;
        var claimed = false;
        var releaseReservation = true;
        var added = false;
        try
        {
            ct.ThrowIfCancellationRequested();
            if (!attachment.TryClaimOutboundRegistration())
            {
                releaseReservation = false;
                throw new ServiceProtocolException("Outbound stream attachment is already registered.");
            }
            claimed = true;
            attachment.ThrowIfOwnedSourceDisposed();
            state = new RpcStreamSendState(attachment.Handle.StreamId, ct, grantExpiry);
            if (!_senders.TryAdd(state.StreamId, state))
            {
                throw new ServiceProtocolException($"Duplicate outbound stream id '{attachment.Handle.StreamId}'.");
            }
            added = true;
            CompleteOutboundRegistration(state);
            rows[0] = (attachment, state);
            return new RpcOutboundStreamSet(this, _serializer, rows);
        }
        catch
        {
            if (added)
            {
                RemoveOutbound(state!);
            }
            else
            {
                state?.Dispose();
            }
            if (claimed)
            {
                attachment.ReleaseOutboundRegistration();
            }
            if (releaseReservation)
            {
                ReleaseOutboundReservation(attachment.Handle.StreamId);
            }
            throw;
        }
    }
    public bool TryAddCredit(Payload frame) =>
        TryAddCredit(frame.Memory, out _);
    public bool TryAddCredit(ReadOnlyMemory<byte> frame) =>
        TryAddCredit(frame, out _);

    /// <summary>False for a malformed frame; <paramref name="unknownStream"/> when it names no outbound stream.</summary>
    public bool TryAddCredit(ReadOnlyMemory<byte> frame, out bool unknownStream)
    {
        unknownStream = false;
        if (!MessageFramer.TryReadFrameHeader(frame, out var streamId, out _) ||
            streamId <= 0 ||
            !RpcRawFrame.TryReadInt32(frame, out var count) ||
            !RpcStreamCreditWindow.IsValidCount(count))
        {
            return false;
        }
        if (_senders.TryGetValue(streamId, out var state))
        {
            return state.AddCredit(count);
        }

        AfterOutboundSenderMissForTest?.Invoke(streamId);
        if (!_reservedOutbound.ContainsKey(streamId))
        {
            if (_senders.TryGetValue(streamId, out state))
            {
                return state.AddCredit(count);
            }

            unknownStream = true;
            return true;
        }

        return BufferReservedOutboundCredit(streamId, count);
    }

    /// <summary>Cancels an outbound stream on the remote's request; false when the id names no outbound stream.</summary>
    public bool CancelOutbound(int streamId)
    {
        if (_senders.TryGetValue(streamId, out var state))
        {
            CancelRemotely(state);
            return true;
        }

        AfterOutboundSenderMissForTest?.Invoke(streamId);
        if (!_reservedOutbound.ContainsKey(streamId))
        {
            if (!_senders.TryGetValue(streamId, out state))
            {
                return false;
            }

            CancelRemotely(state);
            return true;
        }

        _canceledOutbound.TryAdd(streamId, 0);
        if (_senders.TryGetValue(streamId, out state) &&
            _canceledOutbound.TryRemove(streamId, out _))
        {
            CancelRemotely(state);
        }
        else if (!_reservedOutbound.ContainsKey(streamId))
        {
            _canceledOutbound.TryRemove(streamId, out _);
        }

        return true;
    }

    private void CancelRemotely(RpcStreamSendState state)
    {
        if (state.MarkRemoteCanceled())
        {
            // The pump already stopped without a terminal frame; the receiver's tombstone waits for one.
            AcknowledgeRemoteCancelInBackground(state.StreamId);
            return;
        }

        state.CancelInBackground();
    }

    internal void RemoveOutbound(
        RpcStreamSendState state,
        bool completed = false,
        bool disposeInBackground = false)
    {
        if (!state.TryClaimRemoval())
        {
            return;
        }

        // Only this state's cleanup may clear tracking, while it still occupies the ID.
        // Vacating the slot first would let cleanup erase a replacement's reservation.
        _lateControl.Grant();
        _pendingCredits.TryRemove(state.StreamId, out _);
        _reservedOutbound.TryRemove(state.StreamId, out _);
        _canceledOutbound.TryRemove(state.StreamId, out _);
        _senders.TryRemove(state.StreamId, out _);
        if (completed)
        {
            state.DisposeAfterCompletion();
        }
        else
        {
            if (disposeInBackground)
            {
                state.DisposeInBackground();
            }
            else
            {
                state.Dispose();
            }
        }
    }

    private RpcStreamSendState GetSender(int streamId) =>
        _senders.TryGetValue(streamId, out var state)
            ? state
            : throw new ServiceConnectionException($"Stream '{streamId}' is no longer active.");

    private void CompleteOutboundRegistration(RpcStreamSendState state)
    {
        DrainPendingOutbound(state);
        _reservedOutbound.TryRemove(state.StreamId, out _);
        DrainPendingOutbound(state);
    }

    private void DrainPendingOutbound(RpcStreamSendState state)
    {
        if (_canceledOutbound.TryRemove(state.StreamId, out _))
        {
            state.Cancel();
            AcknowledgeRemoteCancelInBackground(state.StreamId);
            throw new OperationCanceledException("Stream was canceled before registration.");
        }

        if (_pendingCredits.TryRemove(state.StreamId, out var credits))
        {
            if (!state.AddCredit(credits))
            {
                throw new ServiceProtocolException("Pending stream credits exceeded the receiver window.");
            }
        }
    }

    private bool BufferReservedOutboundCredit(int streamId, int count)
    {
        AfterReservedOutboundCreditObservedForTest?.Invoke(streamId);
        return RpcStreamCreditWindow.TryBufferReserved(
            _pendingCredits,
            _senders,
            _reservedOutbound,
            streamId,
            count);
    }
}
