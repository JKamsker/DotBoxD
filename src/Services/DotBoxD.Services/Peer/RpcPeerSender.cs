using DotBoxD.Services.Buffers;
using DotBoxD.Services.Exceptions;
using DotBoxD.Services.Protocol;
using DotBoxD.Services.Transport;

namespace DotBoxD.Services.Peer;

internal sealed class RpcPeerSender
{
    private readonly IRpcChannel _channel;
    private readonly IRpcValueTaskChannel? _valueTaskChannel;
    private readonly IRpcFrameChannel? _frameChannel;
    private readonly IValidatedSerialFrameChannel? _validatedSerialFrameChannel;
    private readonly Func<bool> _isClosed;
    // Never disposed: that would drop the sends waiting for it, which would then never complete.
    private readonly SemaphoreSlim _sendLock = new(1, 1);

    private readonly SendBacklog? _backlog;

    public RpcPeerSender(IRpcChannel channel, Func<bool> isClosed, int? maxPendingFrames = null, Action? onBacklog = null)
    {
        _channel = channel;
        _valueTaskChannel = channel as IRpcValueTaskChannel;
        _frameChannel = channel as IRpcFrameChannel;
        _validatedSerialFrameChannel = channel as IValidatedSerialFrameChannel;
        _isClosed = isClosed;
        _backlog = maxPendingFrames is { } limit ? new SendBacklog(limit, onBacklog) : null;
        ValidatedFrameSender = _validatedSerialFrameChannel is null
            ? null
            : new ValidatedOwnedFrameSender(SendFrameValueAsync);
    }

    public ValidatedOwnedFrameSender? ValidatedFrameSender { get; }

    /// <summary>
    /// Whether a frame is being written. Only closing the channel is sure to end a write that the remote does not read:
    /// the built-in channels, also behind a wrapper, ignore cancellation once a write started.
    /// </summary>
    public bool HasWriteInProgress => _validatedSerialFrameChannel?.HasWriteInProgress ?? _sendLock.CurrentCount == 0;

    // With a limit configured, every send is counted from the moment it starts until its write finishes. A remote
    // peer that stops reading parks the write in progress and everything queued behind it; past the limit the send is
    // refused and the connection is closed, which fails the parked sends and releases their frames. Without a limit
    // the uncounted path below runs unchanged.
    public Task SendAsync(ReadOnlyMemory<byte> data, CancellationToken ct)
    {
        if (_backlog is not { } backlog)
        {
            return SendCoreAsync(data, ct);
        }

        if (!backlog.TryEnter())
        {
            return Task.FromException(backlog.Refused());
        }

        Task send;
        try
        {
            send = SendCoreAsync(data, ct);
        }
        catch
        {
            _backlog!.Exit();
            throw;
        }

        if (send.IsCompleted)
        {
            _backlog!.Exit();
            return send;
        }

        return CountedAsync(send);
    }

    private async Task CountedAsync(Task send)
    {
        try
        {
            await send.ConfigureAwait(false);
        }
        finally
        {
            _backlog!.Exit();
        }
    }

    private async ValueTask CountedAsync(ValueTask send)
    {
        try
        {
            await send.ConfigureAwait(false);
        }
        finally
        {
            _backlog!.Exit();
        }
    }

    private Task SendCoreAsync(ReadOnlyMemory<byte> data, CancellationToken ct)
    {
        var validatedSerialFrameChannel = _validatedSerialFrameChannel;
        if (validatedSerialFrameChannel is null)
        {
            return SendSlowAsync(data, ct);
        }

        if (_isClosed())
        {
            return Task.FromException(new ServiceConnectionException("Connection closed."));
        }

        if (ct.IsCancellationRequested)
        {
            return Task.FromCanceled(ct);
        }

        return validatedSerialFrameChannel.SendValueAsync(data, ct).AsTask();
    }

    private async Task SendSlowAsync(ReadOnlyMemory<byte> data, CancellationToken ct)
    {
        if (_isClosed())
        {
            throw new ServiceConnectionException("Connection closed.");
        }

        await _sendLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_isClosed())
            {
                throw new ServiceConnectionException("Connection closed.");
            }

            if (_valueTaskChannel is null)
            {
                await _channel.SendAsync(data, ct).ConfigureAwait(false);
            }
            else
            {
                await _valueTaskChannel.SendValueAsync(data, ct).ConfigureAwait(false);
            }
        }
        finally
        {
            _sendLock.Release();
        }
    }

    public ValueTask SendFrameValueAsync(PooledBufferWriter frame, CancellationToken ct)
    {
        if (_backlog is not { } backlog)
        {
            return SendFrameCoreAsync(frame, ct);
        }

        if (!backlog.TryEnter())
        {
            frame.Dispose();
            return new ValueTask(Task.FromException(backlog.Refused()));
        }

        ValueTask send;
        try
        {
            send = SendFrameCoreAsync(frame, ct);
        }
        catch
        {
            _backlog!.Exit();
            throw;
        }

        if (send.IsCompletedSuccessfully)
        {
            send.GetAwaiter().GetResult();
            _backlog!.Exit();
            return default;
        }

        return CountedAsync(send);
    }

    private ValueTask SendFrameCoreAsync(PooledBufferWriter frame, CancellationToken ct)
    {
        var validatedSerialFrameChannel = _validatedSerialFrameChannel;
        if (validatedSerialFrameChannel is not null)
        {
            if (_isClosed())
            {
                return ClosedFrame(frame);
            }

            return validatedSerialFrameChannel.SendFrameValueAsync(frame, ct);
        }

        return SendFrameSlowAsync(frame, ct);
    }

    private async ValueTask SendFrameSlowAsync(PooledBufferWriter frame, CancellationToken ct)
    {
        if (_frameChannel is null)
        {
            try
            {
                MessageFramer.ValidateOutgoingFrame(frame.WrittenSpan);
                await SendCoreAsync(frame.WrittenMemory, ct).ConfigureAwait(false);
            }
            finally
            {
                frame.Dispose();
            }

            return;
        }

        if (_isClosed())
        {
            frame.Dispose();
            throw new ServiceConnectionException("Connection closed.");
        }

        try
        {
            await _sendLock.WaitAsync(ct).ConfigureAwait(false);
        }
        catch
        {
            frame.Dispose();
            throw;
        }

        try
        {
            if (_isClosed())
            {
                throw new ServiceConnectionException("Connection closed.");
            }

            MessageFramer.ValidateOutgoingFrame(frame.WrittenSpan);
            var pendingSend = _frameChannel.SendFrameValueAsync(frame, ct);
            frame = null!;
            await pendingSend.ConfigureAwait(false);
        }
        finally
        {
            frame?.Dispose();
            _sendLock.Release();
        }
    }

    private static ValueTask ClosedFrame(PooledBufferWriter frame)
    {
        frame.Dispose();
        return new ValueTask(Task.FromException(new ServiceConnectionException("Connection closed.")));
    }
}
