using DotBoxD.Services.Buffers;
using DotBoxD.Services.Diagnostics;
using DotBoxD.Services.Exceptions;
using DotBoxD.Services.Protocol;
using DotBoxD.Services.Streaming.Frames;

namespace DotBoxD.Services.Streaming.Core;

internal sealed partial class RpcStreamManager
{
    internal const string StreamItemOverBudgetMessage = "Stream item exceeds the inbound decoded element budget.";
    internal const string StreamCreditExceededMessage = "Stream data arrived without granted credit.";

    public RpcStreamReceiver GetRegisteredInbound(RpcStreamHandle handle)
    {
        RpcStreamValidation.ValidateStreamId(handle.StreamId);
        RpcStreamValidation.ValidateKind(handle.Kind);
        if (!_receivers.TryGetValue(handle.StreamId, out var existing))
        {
            _canceledInbound.ThrowIfOverflowed();
            throw new ServiceProtocolException($"Inbound stream id '{handle.StreamId}' was not registered.");
        }

        if (existing.Handle.Kind != handle.Kind)
        {
            throw new ServiceProtocolException(
                $"Inbound stream id '{handle.StreamId}' is '{existing.Handle.Kind}', not '{handle.Kind}'.");
        }

        return existing;
    }

    public RpcStreamReceiver RegisterInboundResponse(RpcStreamHandle handle, CancellationToken ct) =>
        RegisterInbound(handle, ct, claimed: true);

    /// <summary>Registers a request's declared streams, returning their receivers (null when none were declared).</summary>
    public RpcStreamReceiver[]? RegisterInbound(RpcStreamHandle[]? handles, CancellationToken ct)
    {
        if (handles is null)
        {
            return null;
        }

        if (handles.Length == 1)
        {
            return [RegisterInbound(handles[0], ct, claimed: false)];
        }

        EnsureCanRegisterInbound(handles.Length);
        return RegisterInboundMany(handles, ct);
    }

    private RpcStreamReceiver[] RegisterInboundMany(RpcStreamHandle[] handles, CancellationToken ct)
    {
        var receivers = new RpcStreamReceiver[handles.Length];
        var registered = new List<int>(handles.Length);
        try
        {
            for (var i = 0; i < handles.Length; i++)
            {
                receivers[i] = RegisterInbound(handles[i], ct, claimed: false);
                registered.Add(handles[i].StreamId);
            }
        }
        catch
        {
            RollBackInboundRegistration(registered);
            throw;
        }

        return receivers;
    }

    private void RollBackInboundRegistration(List<int> registered)
    {
        foreach (var streamId in registered)
        {
            if (!_receivers.TryGetValue(streamId, out var receiver))
            {
                continue;
            }

            try
            {
                RemoveCanceledInbound(streamId);
            }
            catch (Exception ex)
            {
                RpcDiagnostics.Report("Rolled back inbound stream tracking failed", ex);
            }

            receiver.Abort(new ServiceProtocolException("Inbound stream registration failed."));
            // The sender may already hold initial credit; ask it for the terminal frame that clears the tombstone.
            SendCancelInBackground(streamId);
        }
    }

    private RpcStreamReceiver RegisterInbound(RpcStreamHandle handle, CancellationToken ct, bool claimed)
    {
        RpcStreamValidation.ValidateStreamId(handle.StreamId);
        RpcStreamValidation.ValidateKind(handle.Kind);
        RpcStreamReceiver receiver;
        lock (InboundGate)
        {
            _canceledInbound.ThrowIfOverflowed();
            EnsureInboundCapacityLocked(1);
            if (_canceledInbound.Contains(handle.StreamId))
            {
                throw new ServiceProtocolException(
                    $"Inbound stream id '{handle.StreamId}' is awaiting a terminal frame after local cancellation.");
            }

            receiver = new RpcStreamReceiver(this, handle, _budget);
            if (!_receivers.TryAdd(handle.StreamId, receiver) &&
                (!_receivers.TryGetValue(handle.StreamId, out var existing) ||
                 !existing.IsCompleted ||
                 !_receivers.TryUpdate(handle.StreamId, receiver, existing)))
            {
                throw new ServiceProtocolException($"Inbound stream id '{handle.StreamId}' is already active.");
            }

            Interlocked.Increment(ref _activeInboundCount);
        }

        // With an inbound stream byte bound, a request stream gets credit only when its handler claims it
        // (RpcStreamingContext), so data for queued requests or never-read streams cannot pin memory.
        if (_budget is null)
        {
            receiver.SendCreditBestEffort(WindowSize, ct);
        }
        else if (claimed)
        {
            receiver.ActivateCredit();
        }

        return receiver;
    }

    private void EnsureCanRegisterInbound(int count)
    {
        lock (InboundGate)
        {
            _canceledInbound.ThrowIfOverflowed();
            EnsureInboundCapacityLocked(count);
        }
    }

    private void EnsureInboundCapacityLocked(int count)
    {
        var active = Volatile.Read(ref _activeInboundCount);
        var available = _maxInboundStreamsPerPeer - active;
        if (count <= available)
        {
            return;
        }

        throw new ServiceProtocolException(
            $"Inbound stream capacity exceeded: {count} requested, {Math.Max(available, 0)} available, maximum active inbound streams per peer is {_maxInboundStreamsPerPeer}.");
    }

    public bool TryAcceptItem(int streamId, Payload frame) => TryAcceptBudgetedItem(streamId, frame, out _);

    /// <summary>
    /// Accepts an inbound stream item frame. <paramref name="violation"/> reports a frame the remote peer was not
    /// allowed to send: an item-stream frame that declared more elements than the peer's decoded element budget
    /// (consumed without decoding; the stream is faulted and the sender asked to stop), or, under an inbound stream
    /// byte bound, a chunk sent without granted credit (dropped; the stream is aborted). The caller only has to
    /// report it.
    /// </summary>
    public bool TryAcceptBudgetedItem(int streamId, Payload frame, out string? violation)
    {
        violation = null;
        if (!_receivers.TryGetValue(streamId, out var receiver))
        {
            return _canceledInbound.TryConsumeItem(streamId, frame);
        }

        AfterInboundReceiverObservedForTest?.Invoke(streamId, receiver);
        if (_itemElementBudget is { } budget &&
            receiver.Handle.Kind == RpcStreamKind.Items &&
            !budget.IsWithinElementBudget(frame.Memory.Slice(MessageFramer.HeaderSize), _maxItemElements))
        {
            violation = StreamItemOverBudgetMessage;
            frame.Dispose();
            receiver.Fault(new ServiceProtocolException(StreamItemOverBudgetMessage));
            return true;
        }

        var result = receiver.TryAccept(frame);
        if (result == RpcStreamAcceptResult.CreditExceeded)
        {
            violation = StreamCreditExceededMessage;
            return true;
        }

        return result is RpcStreamAcceptResult.Accepted or RpcStreamAcceptResult.Consumed or RpcStreamAcceptResult.Rejected ||
            _canceledInbound.TryConsumeItem(streamId, frame);
    }

    public bool TryCompleteInbound(int streamId) => TryCompleteInbound(streamId, error: null);

    public void CompleteInbound(int streamId) => _ = TryCompleteInbound(streamId);

    public void CompleteInbound(int streamId, Exception? error) =>
        _ = TryCompleteInbound(streamId, error);

    private bool TryCompleteInbound(int streamId, Exception? error)
    {
        lock (InboundGate)
        {
            if (_receivers.TryGetValue(streamId, out var receiver))
            {
                receiver.Complete(error);
                return true;
            }

            return _canceledInbound.TryRemove(streamId);
        }
    }

    public bool TryCompleteInboundError(Payload frame) =>
        TryCompleteInboundError(frame.Memory);

    public bool TryCompleteInboundError(ReadOnlyMemory<byte> frame) =>
        TryCompleteInboundError(frame, out _);

    public bool TryCompleteInboundError(ReadOnlyMemory<byte> frame, out bool malformed)
    {
        malformed = false;
        if (!RpcStreamErrorFrameReader.TryRead(frame, _serializer, out var streamId, out var response))
        {
            malformed = true;
            return false;
        }

        return TryCompleteInbound(
            streamId,
            RpcErrors.FromRemote(response.ErrorMessage, response.ErrorType, "Remote stream failed."));
    }

    public void RemoveInbound(int streamId) => AbortInbound(streamId);

    internal void RemoveCompletedInbound(RpcStreamReceiver receiver)
    {
        lock (InboundGate)
        {
            var streamId = receiver.Handle.StreamId;
            if (_receivers.TryGetValue(streamId, out var current) &&
                ReferenceEquals(current, receiver))
            {
                _receivers.TryRemove(streamId, out _);
            }
        }
    }

    internal void RemoveCanceledInbound(int streamId)
    {
        lock (InboundGate)
        {
            try
            {
                _canceledInbound.Add(streamId);
            }
            finally
            {
                _receivers.TryRemove(streamId, out _);
            }
        }
    }

    /// <summary>
    /// Ends a request's stream: unregisters it if it is still the registered receiver for its id, aborts it, and
    /// returns everything it holds against the byte budget.
    /// </summary>
    internal void RetireInbound(RpcStreamReceiver receiver)
    {
        RemoveCompletedInbound(receiver);
        receiver.Abort(NoLongerActive(receiver.Handle.StreamId), retire: true);
    }

    private void AbortInbound(int streamId)
    {
        if (_receivers.TryRemove(streamId, out var receiver))
        {
            receiver.Abort(NoLongerActive(streamId), retire: true);
        }
    }

    private static ServiceConnectionException NoLongerActive(int streamId) =>
        new($"Stream '{streamId}' is no longer active.");
}
