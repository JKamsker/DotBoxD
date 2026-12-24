using DotArena.Server.Operator;
using DotArena.Server.Plugins.Hosting;
using DotBoxD.Services.Buffers;
using DotBoxD.Services.Transport;

namespace DotArena.Server.Plugins.Lifecycle;

/// <summary>
/// Decorates a server transport so every framed IPC message and its byte size is counted per plugin. This is
/// what makes the operator panel's IPC numbers real measurements rather than estimates. It also paces what a
/// worker sends: past <see cref="ArenaLimits.WorkerFramesPerSecond"/> frames or
/// <see cref="ArenaLimits.WorkerBytesPerSecond"/> bytes, the host waits before reading the next frame. The worker's
/// writes then block, so a flood costs the host at most that many decodes and dispatches per second, and a plugin
/// that is merely chatty is slowed down rather than cut off. <paramref name="onThrottled"/> is told (at most every
/// 10 seconds) when that happens.
/// </summary>
internal sealed class CountingServerTransport(
    IServerTransport inner, PluginCounters counters, ArenaLimits limits, Action<string> onThrottled) : IServerTransport
{
    public Task StartAsync(CancellationToken ct = default) => inner.StartAsync(ct);

    public async Task<IRpcChannel> AcceptAsync(CancellationToken ct = default)
        => new CountingChannel(await inner.AcceptAsync(ct).ConfigureAwait(false), counters, limits, onThrottled);

    public Task StopAsync(CancellationToken ct = default) => inner.StopAsync(ct);

    public ValueTask DisposeAsync() => inner.DisposeAsync();

    private sealed class CountingChannel(IRpcChannel inner, PluginCounters counters, ArenaLimits limits, Action<string> onThrottled)
        : IRpcChannel
    {
        // One reader at a time (the peer's receive loop), so the buckets need no lock.
        private readonly TokenBucket _frames = new(limits.WorkerFramesPerSecond, limits.WorkerFramesPerSecond);
        private readonly TokenBucket _bytes = new(limits.WorkerBytesPerSecond, limits.WorkerBurstBytes);
        private long _reported;

        public bool IsConnected => inner.IsConnected;

        public string RemoteEndpoint => inner.RemoteEndpoint;

        public Task SendAsync(ReadOnlyMemory<byte> data, CancellationToken ct = default)
        {
            Interlocked.Increment(ref counters.FramesOut);
            Interlocked.Add(ref counters.BytesOut, data.Length);
            return inner.SendAsync(data, ct);
        }

        public async Task<Payload> ReceiveAsync(CancellationToken ct = default)
        {
            var payload = await inner.ReceiveAsync(ct).ConfigureAwait(false);
            if (payload.Length == 0)
            {
                return payload;
            }

            Interlocked.Increment(ref counters.FramesIn);
            Interlocked.Add(ref counters.BytesIn, payload.Length);
            var wait = Max(_frames.Take(1), _bytes.Take(payload.Length));
            if (wait > TimeSpan.Zero)
            {
                Interlocked.Add(ref counters.ThrottledTicks, wait.Ticks);
                Report();
                try
                {
                    await Task.Delay(wait, ct).ConfigureAwait(false);
                }
                catch
                {
                    payload.Dispose();
                    throw;
                }
            }

            return payload;
        }

        public ValueTask DisposeAsync() => inner.DisposeAsync();

        private static TimeSpan Max(TimeSpan a, TimeSpan b) => a > b ? a : b;

        private void Report()
        {
            var now = Environment.TickCount64;
            if (_reported == 0 || now - _reported >= 10_000)
            {
                _reported = now;
                onThrottled($"sending faster than {limits.WorkerFramesPerSecond} frames or {limits.WorkerBytesPerSecond / 1024} KB per second; slowed down");
            }
        }
    }

    // Takes always succeed; the result is how long the caller must wait for the allowance to cover it.
    private sealed class TokenBucket(int perSecond, int burst)
    {
        private double _allowance = burst;
        private long _refilled = Environment.TickCount64;

        public TimeSpan Take(int amount)
        {
            var now = Environment.TickCount64;
            _allowance = Math.Min(burst, _allowance + (now - _refilled) * (double)perSecond / 1000);
            _refilled = now;
            _allowance -= amount;
            return _allowance >= 0 ? TimeSpan.Zero : TimeSpan.FromSeconds(-_allowance / perSecond);
        }
    }
}
