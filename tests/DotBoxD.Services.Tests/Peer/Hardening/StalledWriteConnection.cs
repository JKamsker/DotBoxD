using System.Threading.Channels;
using DotBoxD.Services.Buffers;
using DotBoxD.Services.Transport;

namespace DotBoxD.Services.Tests.Peer.Hardening;

/// <summary>
/// A connection whose remote side sends the scripted frames but never reads: every write waits until the connection
/// is disposed, then fails like a write to a closed pipe.
/// </summary>
internal sealed class StalledWriteConnection : IRpcChannel
{
    private readonly Channel<Payload> _inbound = Channel.CreateUnbounded<Payload>(
        new UnboundedChannelOptions { SingleReader = true });
    private readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _receiveCount;
    private int _writesStarted;

    public bool IsConnected => !_closed.Task.IsCompleted;

    public string RemoteEndpoint => "stalled-write://remote";

    public int ReceiveCount => Volatile.Read(ref _receiveCount);

    public int WritesStarted => Volatile.Read(ref _writesStarted);

    public void Enqueue(Payload frame) => _inbound.Writer.TryWrite(frame);

    /// <summary>Ends the remote's sending side; writes stay parked.</summary>
    public void CloseRemote() => _inbound.Writer.TryComplete();

    public async Task SendAsync(ReadOnlyMemory<byte> data, CancellationToken ct = default)
    {
        Interlocked.Increment(ref _writesStarted);
        await _closed.Task.WaitAsync(ct).ConfigureAwait(false);
        throw new IOException("The connection was closed.");
    }

    public async Task<Payload> ReceiveAsync(CancellationToken ct = default)
    {
        try
        {
            var frame = await _inbound.Reader.ReadAsync(ct).ConfigureAwait(false);
            Interlocked.Increment(ref _receiveCount);
            return frame;
        }
        catch (ChannelClosedException)
        {
            return Payload.Empty;
        }
    }

    public ValueTask DisposeAsync()
    {
        _closed.TrySetResult();
        _inbound.Writer.TryComplete();
        return default;
    }
}
