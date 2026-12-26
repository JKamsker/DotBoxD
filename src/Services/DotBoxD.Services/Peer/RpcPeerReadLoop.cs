using DotBoxD.Services.Client;
using DotBoxD.Services.Diagnostics;
using DotBoxD.Services.Exceptions;
using DotBoxD.Services.Server;
using DotBoxD.Services.Streaming.Core;
using DotBoxD.Services.Transport;

namespace DotBoxD.Services.Peer;

internal sealed class RpcPeerReadLoop
{
    private readonly IRpcChannel _channel;
    private readonly IRpcValueTaskChannel? _valueTaskChannel;
    private readonly IRpcFrameChannel? _frameChannel;
    private readonly RpcPeerInboundDispatcher _inbound;
    private readonly RpcPeerOutboundInvoker _outbound;
    private readonly RpcStreamManager _streams;
    private readonly RpcPeerFrameProcessor _frameProcessor;
    private readonly Func<bool> _hasWriteInProgress;
    private readonly Action _markClosed;
    private readonly Action<Exception> _readError;
    private readonly Action<Exception?> _disconnected;
    private int _stopped;

    public RpcPeerReadLoop(
        IRpcChannel channel,
        RpcPeerInboundDispatcher inbound,
        RpcPeerOutboundInvoker outbound,
        RpcStreamManager streams,
        RpcPeerFrameProcessor frameProcessor,
        Func<bool> hasWriteInProgress,
        Action markClosed,
        Action<Exception> readError,
        Action<Exception?> disconnected)
    {
        _channel = channel;
        _valueTaskChannel = channel as IRpcValueTaskChannel;
        _frameChannel = channel as IRpcFrameChannel;
        _inbound = inbound;
        _outbound = outbound;
        _streams = streams;
        _frameProcessor = frameProcessor;
        _hasWriteInProgress = hasWriteInProgress;
        _markClosed = markClosed;
        _readError = readError;
        _disconnected = disconnected;
    }

    public async Task RunAsync(CancellationToken ct)
    {
        Exception? readError = null;
        try
        {
            await ReadFramesAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Expected during shutdown.
        }
        catch (Exception ex)
        {
            readError = ex;
        }
        finally
        {
            if (!ct.IsCancellationRequested)
            {
                await StopAfterRemoteCloseAsync(readError).ConfigureAwait(false);
            }
        }
    }

    private async Task ReadFramesAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && _channel.IsConnected)
        {
            RpcFrame frame;
            try
            {
                if (_frameChannel is not null)
                {
                    frame = await _frameChannel.ReceiveFrameValueAsync(ct).ConfigureAwait(false);
                }
                else
                {
                    var payload = _valueTaskChannel is null
                        ? await _channel.ReceiveAsync(ct).ConfigureAwait(false)
                        : await _valueTaskChannel.ReceiveValueAsync(ct).ConfigureAwait(false);
                    frame = new RpcFrame(payload);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }

            if (ct.IsCancellationRequested)
            {
                frame.Dispose();
                break;
            }

            if (frame.Length == 0)
            {
                frame.Dispose();
                break;
            }

            var disposeFrame = true;
            try
            {
                disposeFrame = await _frameProcessor.ShouldDisposeAsync(frame, ct).ConfigureAwait(false);
            }
            finally
            {
                if (disposeFrame)
                {
                    frame.Dispose();
                }
            }
        }
    }

    /// <summary>
    /// Gives up on a remote that stopped reading: closes the channel, which fails the parked writes, and runs the
    /// remote-close teardown. Closing a channel does not always end a read in progress (synchronous pipes, a stream
    /// the connection does not own), and until the read returns nothing else fails the pending calls or raises the
    /// disconnect. Whichever of this and the loop's own exit comes first does the teardown; the other is a no-op.
    /// </summary>
    public async Task DropStalledRemoteAsync()
    {
        try
        {
            await _channel.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException)
        {
            // The teardown below reports the connection's end; a failing close has nothing to add.
        }

        await StopAfterRemoteCloseAsync(new ServiceConnectionException("The remote peer stopped reading.")).ConfigureAwait(false);
    }

    private async Task StopAfterRemoteCloseAsync(Exception? readError)
    {
        if (Interlocked.Exchange(ref _stopped, 1) != 0)
        {
            return;
        }

        _markClosed();
        _outbound.FailPending(
            readError is null
                ? new ServiceConnectionException("Connection closed.")
                : new ServiceConnectionException("Connection lost.", readError));
        _streams.Stop();
        var inboundStopped = _inbound.StopAsync();
        if (_hasWriteInProgress())
        {
            // The remote may no longer read it, and the stop above or an upload may wait for it.
            CloseChannelInBackground();
        }

        await inboundStopped.ConfigureAwait(false);

        if (readError is not null)
        {
            _readError(readError);
        }

        _disconnected(readError);
    }

    private void CloseChannelInBackground() =>
        _ = Task.Run(async () =>
        {
            try
            {
                await _channel.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                RpcDiagnostics.Report("Channel dispose after remote close failed", ex);
            }
        });
}
