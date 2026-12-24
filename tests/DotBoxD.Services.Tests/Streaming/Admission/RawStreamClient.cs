using System.Threading.Channels;
using DotBoxD.Codecs.MessagePack;
using DotBoxD.Services.Protocol;
using DotBoxD.Services.Tests.Support;

namespace DotBoxD.Services.Tests.Streaming.Admission;

/// <summary>
/// A hand-driven remote peer: writes raw request and stream frames (ignoring credit when told to) and records every
/// frame the peer under test sends back, so tests can observe exactly when stream credit is granted.
/// </summary>
internal sealed class RawStreamClient : IAsyncDisposable
{
    private readonly PipeConnection _connection;
    private readonly Channel<(int Id, MessageType Type, byte[] Frame)> _received =
        Channel.CreateUnbounded<(int, MessageType, byte[])>();
    private readonly Task _pump;

    public RawStreamClient(PipeConnection connection)
    {
        _connection = connection;
        _pump = Task.Run(PumpAsync);
    }

    public static MessagePackRpcSerializer Serializer { get; } = new();

    public async Task SendRequestAsync(int messageId, string service, string method, int payload, params RpcStreamHandle[] streams)
    {
        using var argument = new DotBoxD.Services.Buffers.PooledBufferWriter();
        Serializer.Serialize(argument, payload);
        using var frame = MessageFramer.FrameMessage(
            Serializer,
            messageId,
            MessageType.Request,
            new RpcRequest
            {
                MessageId = messageId,
                ServiceName = service,
                MethodName = method,
                Streams = streams.Length == 0 ? null : streams,
            },
            argument.WrittenSpan);
        await _connection.SendAsync(frame.Memory);
    }

    public async Task SendChunkAsync(int streamId, int payloadBytes)
    {
        using var frame = MessageFramer.FrameToPayload(streamId, MessageType.StreamItem, new byte[payloadBytes]);
        await _connection.SendAsync(frame.Memory);
    }

    public async Task SendCompleteAsync(int streamId)
    {
        using var frame = MessageFramer.FrameToPayload(streamId, MessageType.StreamComplete, Array.Empty<byte>());
        await _connection.SendAsync(frame.Memory);
    }

    /// <summary>Waits for the next frame of <paramref name="type"/>, skipping others; null when none arrives in time.</summary>
    public async Task<(int Id, byte[] Frame)?> WaitForAsync(MessageType type, TimeSpan timeout)
    {
        using var cts = new CancellationTokenSource(timeout);
        try
        {
            while (true)
            {
                var (id, received, frame) = await _received.Reader.ReadAsync(cts.Token);
                if (received == type)
                {
                    return (id, frame);
                }
            }
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            return null;
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _connection.DisposeAsync();
        await _pump.ConfigureAwait(false);
    }

    private async Task PumpAsync()
    {
        try
        {
            while (true)
            {
                using var frame = await _connection.ReceiveAsync();
                if (frame.Length == 0 || !MessageFramer.TryReadFrameHeader(frame.Memory, out var id, out var type))
                {
                    break;
                }

                await _received.Writer.WriteAsync((id, type, frame.Memory.ToArray()));
            }
        }
        catch (Exception ex) when (ex is ObjectDisposedException or InvalidOperationException or OperationCanceledException)
        {
            // The connection closed.
        }
        finally
        {
            _received.Writer.TryComplete();
        }
    }
}
