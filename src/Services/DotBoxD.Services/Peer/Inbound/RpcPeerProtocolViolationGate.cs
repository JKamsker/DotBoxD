using System.Diagnostics;
using DotBoxD.Services.Protocol;

namespace DotBoxD.Services.Peer.Inbound;

/// <summary>
/// Counts protocol violations from the remote peer in one-second windows. Without a limit it only forwards
/// reports to <see cref="RpcPeer.ProtocolError"/>. With one, exceeding it makes the next processed frame
/// fail the read loop, which disconnects the peer exactly like a read error (so owners hanging cleanup off
/// <see cref="RpcPeer.Disconnected"/> still run it). Reports can arrive from dispatch tasks as well as
/// the read loop, so the gate itself never throws from <see cref="Report"/>.
/// </summary>
internal sealed class RpcPeerProtocolViolationGate(
    int? maxPerSecond,
    Action<int, MessageType, string, Exception?> raise)
{
    private static readonly long WindowTicks = Stopwatch.Frequency;
    private readonly object _gate = new();
    private long _windowStart = Stopwatch.GetTimestamp();
    private int _count;
    private int _exceeded;

    public void Report(int messageId, MessageType messageType, string message, Exception? error)
    {
        raise(messageId, messageType, message, error);
        Count();
    }

    /// <summary>Counts a violation that is not surfaced as a <see cref="RpcPeer.ProtocolError"/> event.</summary>
    public void Count()
    {
        if (maxPerSecond is not { } max || Volatile.Read(ref _exceeded) != 0)
        {
            return;
        }

        lock (_gate)
        {
            var now = Stopwatch.GetTimestamp();
            if (now - _windowStart >= WindowTicks)
            {
                _windowStart = now;
                _count = 0;
            }

            if (++_count > max)
            {
                Volatile.Write(ref _exceeded, 1);
            }
        }
    }

    /// <summary>Called by the read loop after each frame; fails it once the limit has been exceeded.</summary>
    public void ThrowIfExceeded()
    {
        if (Volatile.Read(ref _exceeded) != 0)
        {
            throw new InvalidDataException(
                $"The remote peer exceeded {maxPerSecond} protocol errors per second and was disconnected.");
        }
    }
}
