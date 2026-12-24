using System.Buffers;
using DotBoxD.Services.Buffers;
using DotBoxD.Services.Diagnostics;
using DotBoxD.Services.Protocol;
using DotBoxD.Services.Serialization;

namespace DotBoxD.Services.Streaming.Core;

internal sealed partial class RpcStreamManager
{
    public async Task SendStreamItemAsync(int streamId, ReadOnlyMemory<byte> payload, CancellationToken ct)
    {
        var state = GetSender(streamId);
        await state.WaitForCreditAsync(ct).ConfigureAwait(false);
        var frame = RpcRawFrame.RentFrame(streamId, MessageType.StreamItem, payload.Span);
        await SendItemFrameAsync(state, frame, ct).ConfigureAwait(false);
    }

    public async Task SendStreamItemAsync(int streamId, ReadOnlySequence<byte> payload, CancellationToken ct)
    {
        var state = GetSender(streamId);
        await state.WaitForCreditAsync(ct).ConfigureAwait(false);
        var frame = RpcRawFrame.RentFrame(streamId, MessageType.StreamItem, payload);
        await SendItemFrameAsync(state, frame, ct).ConfigureAwait(false);
    }

    public async Task SendStreamItemAsync<T>(
        int streamId,
        T item,
        ISerializer serializer,
        CancellationToken ct)
    {
        var state = GetSender(streamId);
        await state.WaitForCreditAsync(ct).ConfigureAwait(false);
        var frame = PooledBufferWriter.Rent(MessageFramer.HeaderSize);
        try
        {
            RpcRawFrame.WritePrefix(frame, streamId, MessageType.StreamItem);
            serializer.Serialize(frame, item);
            ct.ThrowIfCancellationRequested();
            RpcRawFrame.Complete(frame);
        }
        catch
        {
            frame.Dispose();
            throw;
        }

        await SendItemFrameAsync(state, frame, ct).ConfigureAwait(false);
    }

    private ValueTask SendItemFrameAsync(RpcStreamSendState state, PooledBufferWriter frame, CancellationToken ct)
    {
        if (state.WriteToken.CanBeCanceled)
        {
            return _frameSender.SendAsync(frame, ct);
        }

        if (ct.IsCancellationRequested)
        {
            frame.Dispose();
            return new ValueTask(Task.FromCanceled(ct));
        }

        return _frameSender.SendAsync(frame, CancellationToken.None);
    }

    public Task SendStreamCompleteAsync(int streamId, CancellationToken ct) =>
        SendControlAsync(streamId, MessageType.StreamComplete, ct);

    public Task SendCancelAsync(int streamId, CancellationToken ct) =>
        SendControlAsync(streamId, MessageType.StreamCancel, ct);

    internal void SendCancelInBackground(int streamId) => _ = SendCancelBestEffortAsync(streamId);

    internal void AcknowledgeRemoteCancelInBackground(int streamId) => _ = AcknowledgeRemoteCancelAsync(streamId);

    // A receiver that sent StreamCancel keeps a tombstone until a terminal frame arrives. Send it
    // even though the stream's own token is canceled; connection close still fails a stalled send.
    internal async Task AcknowledgeRemoteCancelAsync(int streamId)
    {
        try
        {
            await SendStreamCompleteAsync(streamId, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            RpcDiagnostics.Report("Stream cancel acknowledgement failed", ex);
        }
    }

    // The caller still reads the stream when its grant expires, so it needs a terminal frame.
    internal async Task SendGrantExpiredAsync(int streamId)
    {
        try
        {
            await SendStreamErrorAsync(streamId, RpcErrors.CapabilityDenied(), CancellationToken.None)
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            RpcDiagnostics.Report("Stream grant expiry notification failed", ex);
        }
    }

    private async Task SendCancelBestEffortAsync(int streamId)
    {
        try
        {
            await SendCancelAsync(streamId, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            RpcDiagnostics.Report("Stream cancel notification failed", ex);
        }
    }

    public async Task SendCreditAsync(int streamId, int count, CancellationToken ct)
    {
        var frame = RpcRawFrame.RentInt32Frame(streamId, MessageType.StreamCredit, count);
        await _frameSender.SendAsync(frame, ct).ConfigureAwait(false);
    }

    public Task SendStreamErrorAsync(int streamId, Exception error, CancellationToken ct) =>
        SendStreamErrorAsync(streamId, RpcErrors.FromException(error, _exceptionTransformer), ct);

    private async Task SendStreamErrorAsync(int streamId, RpcError rpcError, CancellationToken ct)
    {
        var frame = MessageFramer.RentFrameMessage(
            _serializer,
            streamId,
            MessageType.StreamError,
            new RpcResponse
            {
                MessageId = streamId,
                IsSuccess = false,
                ErrorMessage = rpcError.Message,
                ErrorType = rpcError.Type,
            },
            ReadOnlySpan<byte>.Empty);
        await _frameSender.SendAsync(frame, ct).ConfigureAwait(false);
    }

    private async Task SendControlAsync(int streamId, MessageType type, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var frame = RpcRawFrame.RentFrame(streamId, type, ReadOnlySpan<byte>.Empty);
        await _frameSender.SendAsync(frame, ct).ConfigureAwait(false);
    }
}
