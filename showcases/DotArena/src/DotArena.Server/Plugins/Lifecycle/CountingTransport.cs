using DotArena.Server.Operator;
using DotBoxD.Services.Buffers;
using DotBoxD.Services.Transport;

namespace DotArena.Server.Plugins.Lifecycle;

/// <summary>
/// Decorates a server transport so every framed IPC message and its byte size is counted per plugin. This is
/// what makes the operator panel's IPC numbers real measurements rather than estimates.
/// </summary>
internal sealed class CountingServerTransport(IServerTransport inner, PluginCounters counters) : IServerTransport
{
    public Task StartAsync(CancellationToken ct = default) => inner.StartAsync(ct);

    public async Task<IRpcChannel> AcceptAsync(CancellationToken ct = default)
        => new CountingChannel(await inner.AcceptAsync(ct).ConfigureAwait(false), counters);

    public Task StopAsync(CancellationToken ct = default) => inner.StopAsync(ct);

    public ValueTask DisposeAsync() => inner.DisposeAsync();

    private sealed class CountingChannel(IRpcChannel inner, PluginCounters counters) : IRpcChannel
    {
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
            if (payload.Length > 0)
            {
                Interlocked.Increment(ref counters.FramesIn);
                Interlocked.Add(ref counters.BytesIn, payload.Length);
            }

            return payload;
        }

        public ValueTask DisposeAsync() => inner.DisposeAsync();
    }
}
