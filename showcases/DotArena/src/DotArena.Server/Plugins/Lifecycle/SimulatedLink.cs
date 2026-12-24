using System.Diagnostics;
using System.Threading.Channels;
using DotBoxD.Services.Buffers;
using DotBoxD.Services.Transport;

namespace DotArena.Server.Plugins.Lifecycle;

/// <summary>
/// Makes a worker's local pipe behave like a network link with a fixed ping (<c>DotArena:SimulatedPingMs</c>): every
/// frame arrives half a ping after it was sent, in order. Frames travel concurrently, as on a real link, so requests
/// sent together share one ping. Bandwidth, jitter and loss are not simulated.
/// </summary>
internal sealed class SimulatedLink : IRpcChannel
{
    // A full link makes the sender wait, as the pipe itself does.
    private const int MaxFramesInFlight = 4_096;

    // The host paces a worker by when it takes frames from this link, so what the link holds needs its own limit.
    internal const long MaxBytesToHost = 16 * 1024 * 1024;

    private readonly IRpcChannel _inner;
    private readonly TimeSpan _oneWay;
    private readonly CancellationTokenSource _closed = new();
    private readonly Channel<(long Sent, byte[] Frame)> _toWorker = Channel.CreateBounded<(long, byte[])>(MaxFramesInFlight);
    private readonly Channel<(long Sent, Payload Frame)> _toHost = Channel.CreateBounded<(long, Payload)>(MaxFramesInFlight);
    private readonly SemaphoreSlim _bytesArrived = new(0);
    private readonly Task _pumps;
    private long _bytesToHost;
    private int _disposed;

    public SimulatedLink(IRpcChannel inner, TimeSpan ping)
    {
        _inner = inner;
        _oneWay = ping / 2;
        _pumps = Task.WhenAll(PumpToWorkerAsync(), PumpToHostAsync());
    }

    public bool IsConnected => _inner.IsConnected;

    public string RemoteEndpoint => _inner.RemoteEndpoint;

    /// <summary>The channel itself, or behind a simulated link when a ping is configured.</summary>
    public static IRpcChannel Wrap(IRpcChannel channel, TimeSpan ping)
        => ping > TimeSpan.Zero ? new SimulatedLink(channel, ping) : channel;

    // The caller may reuse its buffer as soon as this returns, so the frame is copied.
    public async Task SendAsync(ReadOnlyMemory<byte> data, CancellationToken ct = default)
        => await _toWorker.Writer.WriteAsync((Stopwatch.GetTimestamp(), data.ToArray()), ct).ConfigureAwait(false);

    public async Task<Payload> ReceiveAsync(CancellationToken ct = default)
    {
        if (!await _toHost.Reader.WaitToReadAsync(ct).ConfigureAwait(false) || !_toHost.Reader.TryPeek(out var next))
        {
            return Payload.Empty;
        }

        // The frame stays queued while it travels, so a cancelled receive loses nothing.
        await ArriveAsync(next.Sent, ct).ConfigureAwait(false);
        if (!_toHost.Reader.TryRead(out var arrived))
        {
            return Payload.Empty;
        }

        var left = Interlocked.Add(ref _bytesToHost, -arrived.Frame.Length);
        if (left < MaxBytesToHost && left + arrived.Frame.Length >= MaxBytesToHost)
        {
            _bytesArrived.Release();
        }

        return arrived.Frame;
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        await _closed.CancelAsync().ConfigureAwait(false);
        await _inner.DisposeAsync().ConfigureAwait(false);
        await _pumps.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        while (_toHost.Reader.TryRead(out var undelivered))
        {
            undelivered.Frame.Dispose();
        }
    }

    private async Task PumpToWorkerAsync()
    {
        Exception? failure = null;
        try
        {
            await foreach (var (sent, frame) in _toWorker.Reader.ReadAllAsync(_closed.Token).ConfigureAwait(false))
            {
                await ArriveAsync(sent, _closed.Token).ConfigureAwait(false);
                await _inner.SendAsync(frame, _closed.Token).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            failure = ex;
        }
        finally
        {
            // Later sends fail with what broke the link. The sends so far reported success, so their callers learn it
            // from the receiving side, which would otherwise wait for answers that cannot come.
            _toWorker.Writer.TryComplete(failure);
            _toHost.Writer.TryComplete(failure);
            await _closed.CancelAsync().ConfigureAwait(false);
        }
    }

    private async Task PumpToHostAsync()
    {
        Exception? failure = null;
        try
        {
            while (await _inner.ReceiveAsync(_closed.Token).ConfigureAwait(false) is { Length: > 0 } frame)
            {
                // Not after the write: the receiver may already have taken the frame by then.
                var held = Interlocked.Add(ref _bytesToHost, frame.Length);
                try
                {
                    await _toHost.Writer.WriteAsync((Stopwatch.GetTimestamp(), frame), _closed.Token).ConfigureAwait(false);
                }
                catch
                {
                    frame.Dispose();
                    throw;
                }

                while (held >= MaxBytesToHost)
                {
                    await _bytesArrived.WaitAsync(_closed.Token).ConfigureAwait(false);
                    held = Interlocked.Read(ref _bytesToHost);
                }
            }
        }
        catch (Exception ex)
        {
            failure = ex;
        }
        finally
        {
            // Receives drain what already arrived, then end or fail the way the pipe did.
            _toHost.Writer.TryComplete(failure);
        }
    }

    private async ValueTask ArriveAsync(long sent, CancellationToken ct)
    {
        // Task.Delay may wake slightly early.
        while (_oneWay - Stopwatch.GetElapsedTime(sent) is var left && left > TimeSpan.Zero)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(Math.Ceiling(left.TotalMilliseconds)), ct).ConfigureAwait(false);
        }
    }
}
