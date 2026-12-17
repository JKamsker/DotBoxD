using System.Threading.Channels;
using DotBoxD.Services.Buffers;
using DotBoxD.Services.Diagnostics;
using DotBoxD.Services.Exceptions;
using DotBoxD.Services.Protocol;
using DotBoxD.Services.Streaming.Budget;
using DotBoxD.Services.Streaming.Frames;

namespace DotBoxD.Services.Streaming.Core;

internal sealed class RpcStreamReceiver
{
    private readonly Channel<RpcStreamChunk> _chunks;
    private readonly RpcStreamManager _manager;
    private readonly RpcInboundStreamAccount? _budget;
    private readonly RpcStreamCreditFlusher _credits;
    private RpcOutboundStreamSet? _outboundStreams;
    private int _completed;

    public RpcStreamReceiver(RpcStreamManager manager, RpcStreamHandle handle, RpcInboundStreamBudget? budget = null)
    {
        _manager = manager;
        Handle = handle;
        _budget = budget?.CreateAccount(this);
        _credits = new RpcStreamCreditFlusher(this);
        _chunks = Channel.CreateBounded<RpcStreamChunk>(
            new BoundedChannelOptions(RpcStreamManager.WindowSize)
            {
                FullMode = BoundedChannelFullMode.Wait,
                SingleReader = true,
                SingleWriter = true,
            });
    }

    public RpcStreamHandle Handle { get; }
    internal bool IsCompleted => Volatile.Read(ref _completed) != 0;

    public void AttachOutboundStreams(RpcOutboundStreamSet streams)
    {
        if (Volatile.Read(ref _completed) != 0)
        {
            streams.DisposeInBackground();
            return;
        }

        if (Interlocked.Exchange(ref _outboundStreams, streams) is { } previous)
        {
            previous.DisposeInBackground();
        }

        if (Volatile.Read(ref _completed) != 0 &&
            Interlocked.CompareExchange(ref _outboundStreams, null, streams) == streams)
        {
            streams.DisposeInBackground();
        }
    }

    public RpcStreamAcceptResult TryAccept(Payload frame)
    {
        if (Volatile.Read(ref _completed) != 0)
        {
            frame.Dispose();
            return RpcStreamAcceptResult.Consumed;
        }

        var accountedBytes = 0;
        if (_budget is { } budget)
        {
            accountedBytes = frame.Length;
            var admission = budget.TryAdmitChunk(accountedBytes);
            if (admission != RpcStreamChunkAdmission.Admitted)
            {
                frame.Dispose();
                if (admission == RpcStreamChunkAdmission.Released)
                {
                    return RpcStreamAcceptResult.Consumed;
                }

                RejectExceededWindow(RpcStreamManager.StreamCreditExceededMessage);
                return RpcStreamAcceptResult.CreditExceeded;
            }
        }

        var chunk = new RpcStreamChunk(
            this,
            frame,
            frame.Memory.Slice(MessageFramer.HeaderSize),
            accountedBytes);
        if (_chunks.Writer.TryWrite(chunk))
        {
            return RpcStreamAcceptResult.Accepted;
        }

        chunk.DisposeWithoutCredit();
        return RejectExceededWindow("Stream receiver window was exceeded.");
    }

    private RpcStreamAcceptResult RejectExceededWindow(string message)
    {
        Abort(new InvalidDataException(message));
        _manager.RemoveCompletedInbound(this);
        return RpcStreamAcceptResult.Rejected;
    }

    public async ValueTask<RpcStreamChunk?> ReadChunkAsync(CancellationToken ct)
    {
        try
        {
            while (true)
            {
                if (_chunks.Reader.TryRead(out var chunk))
                {
                    return chunk;
                }

                // Under a byte bound, a reader waiting on an empty stream is served credit first.
                _budget?.Demand();
                if (!await _chunks.Reader.WaitToReadAsync(ct).ConfigureAwait(false))
                {
                    break;
                }
            }

            await _chunks.Reader.Completion.ConfigureAwait(false);
            _manager.RemoveCompletedInbound(this);
            return null;
        }
        catch
        {
            if (_chunks.Reader.Completion.IsCompleted)
            {
                _manager.RemoveCompletedInbound(this);
            }

            throw;
        }
    }

    public bool Complete(Exception? error = null)
    {
        RpcOutboundStreamSet? streams;
        lock (_manager.InboundGate)
        {
            if (Interlocked.Exchange(ref _completed, 1) != 0)
            {
                return false;
            }

            _chunks.Writer.TryComplete(error);
            streams = Interlocked.Exchange(ref _outboundStreams, null);
        }

        _manager.DecrementActiveInbound();
        _budget?.Release();
        streams?.DisposeInBackground();
        return true;
    }

    public void Cancel()
    {
        if (CancelCore(error: null))
        {
            _manager.SendCancelInBackground(Handle.StreamId);
        }
    }

    public ValueTask CancelAsync()
    {
        Cancel();
        return default;
    }

    /// <summary>Like <see cref="Cancel"/>, but the local reader observes <paramref name="error"/>.</summary>
    internal void Fault(Exception error)
    {
        if (CancelCore(error))
        {
            _manager.SendCancelInBackground(Handle.StreamId);
        }
    }

    // retire: the request ended, so return every byte held against the budget, even an abandoned reader's chunk.
    internal void Abort(Exception? error = null, bool retire = false)
    {
        Complete(error);
        DrainChunks();
        if (retire)
        {
            _budget?.Retire();
        }
    }

    /// <summary>
    /// Ends the stream because its request ended: like <see cref="Fault"/>, but a stream still open gets a soft
    /// tombstone, and everything held against the budget is returned. True when the sender must be told to stop.
    /// </summary>
    internal bool Retire(Exception error)
    {
        var sendCancel = CancelCore(error, soft: true);
        _budget?.Retire();
        return sendCancel;
    }

    private bool CancelCore(Exception? error, bool soft = false)
    {
        var sendCancel = TryCompleteForCancel(error, soft);
        if (!sendCancel)
        {
            _manager.RemoveCompletedInbound(this);
        }

        DrainChunks();
        return sendCancel;
    }

    private bool TryCompleteForCancel(Exception? error, bool soft)
    {
        RpcOutboundStreamSet? streams;
        lock (_manager.InboundGate)
        {
            if (Volatile.Read(ref _completed) != 0)
            {
                return false;
            }

            Interlocked.Exchange(ref _completed, 1);
            try
            {
                _manager.RemoveCanceledInbound(Handle.StreamId, soft, credited: _budget?.Activated ?? true);
                _chunks.Writer.TryComplete(error ?? new OperationCanceledException());
            }
            catch (Exception ex)
            {
                RpcDiagnostics.Report("Canceled inbound stream tracking failed", ex);
                _chunks.Writer.TryComplete(ex);
            }

            streams = Interlocked.Exchange(ref _outboundStreams, null);
        }

        _manager.DecrementActiveInbound();
        _budget?.Release();
        streams?.DisposeInBackground();
        return true;
    }

    private void DrainChunks()
    {
        while (_chunks.Reader.TryRead(out var chunk))
        {
            chunk.Dispose();
        }
    }

    /// <summary>
    /// Starts this receiver's credit window. Without a byte bound the window is granted at registration and this
    /// is a no-op; with one, request streams get credit only once their handler claims them.
    /// </summary>
    internal void ActivateCredit() => _budget?.Activate();

    internal void ReleaseChunk(int accountedBytes, bool releaseCredit)
    {
        if (_budget is { } budget)
        {
            budget.ReleaseChunk(accountedBytes, releaseCredit && Volatile.Read(ref _completed) == 0);
        }
        else if (releaseCredit)
        {
            ReleaseCredit();
        }
    }

    public void ReleaseCredit() => SendGrantedCredit(1);

    /// <summary>Sends credit returned or granted by the byte budget, coalesced with any not yet flushed.</summary>
    internal void SendGrantedCredit(int count)
    {
        if (Volatile.Read(ref _completed) == 0)
        {
            _credits.Add(count);
        }
    }

    internal void SendCreditBestEffort(int count, CancellationToken ct) =>
        _ = SendCreditBestEffortAsync(count, ct);

    internal async Task SendCreditBestEffortAsync(int count, CancellationToken ct)
    {
        try
        {
            await _manager.SendCreditAsync(Handle.StreamId, count, ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            RpcDiagnostics.Report("Stream credit notification failed", ex);
            Abort(new ServiceConnectionException("Stream credit notification failed.", ex));
            _manager.RemoveCompletedInbound(this);
        }
    }
}
