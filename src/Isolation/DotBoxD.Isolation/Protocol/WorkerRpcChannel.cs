using DotBoxD.Capabilities;
using DotBoxD.Services.Buffers;
using DotBoxD.Services.Protocol;
using DotBoxD.Services.Transport;

namespace DotBoxD.Isolation;

/// <summary>Bounded unary RPC on the private pipes of one authenticated worker.</summary>
public sealed class WorkerRpcChannel : IAuthenticatedRpcChannel
{
    private readonly StreamConnection _reader;
    private readonly StreamConnection _writer;
    private readonly int _maxFramesPerSecond;
    private readonly Queue<long> _received = new();
    private readonly CapabilitySession? _authenticatedSession;

    public WorkerRpcChannel(Stream input, Stream output,
        int maxFrameBytes = WorkerIpcProtocol.DefaultMaxFrameBytes, int maxFramesPerSecond = 128)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxFramesPerSecond);
        _maxFramesPerSecond = maxFramesPerSecond;
        (_reader, _writer) = CreateConnections(input, output, maxFrameBytes);
    }

    /// <summary>Creates a channel that carries the host session it was authenticated for.</summary>
    public WorkerRpcChannel(Stream input, Stream output, CapabilitySession authenticatedSession,
        int maxFrameBytes = WorkerIpcProtocol.DefaultMaxFrameBytes, int maxFramesPerSecond = 128)
        : this(input, output, maxFrameBytes, maxFramesPerSecond)
    {
        if (authenticatedSession is null)
        {
            DisposeConnections();
            throw new ArgumentNullException(nameof(authenticatedSession));
        }

        _authenticatedSession = authenticatedSession;
    }

    /// <summary>The host session this channel was authenticated for; null on the worker side.</summary>
    public CapabilitySession? AuthenticatedSession => _authenticatedSession;

    public bool IsConnected => _reader.IsConnected && _writer.IsConnected;
    public string RemoteEndpoint => "worker-stdio";

    public Task SendAsync(ReadOnlyMemory<byte> data, CancellationToken ct = default)
        => _writer.SendAsync(data, ct);

    public async Task<Payload> ReceiveAsync(CancellationToken ct = default)
    {
        Payload frame;
        try
        {
            frame = await _reader.ReceiveAsync(ct).ConfigureAwait(false);
        }
        catch (InvalidDataException)
        {
            await DisposeAsync().ConfigureAwait(false);
            throw;
        }
        if (frame.Length == 0)
        {
            return frame;
        }

        var now = Environment.TickCount64;
        while (_received.TryPeek(out var oldest) && now - oldest >= 1000)
        {
            _received.Dequeue();
        }

        if (_received.Count >= _maxFramesPerSecond || !IsUnaryFrame(frame.Memory))
        {
            frame.Dispose();
            await DisposeAsync().ConfigureAwait(false);
            throw new InvalidDataException("Worker frame is malformed, unsupported or over budget.");
        }

        _received.Enqueue(now);
        return frame;
    }

    private static bool IsUnaryFrame(ReadOnlyMemory<byte> data)
    {
        if (!MessageFramer.TryReadFrameHeader(data, out _, out var type))
        {
            return false;
        }
        return type switch
        {
            MessageType.Cancel => data.Length == MessageFramer.HeaderSize,
            MessageType.Request or MessageType.Response or MessageType.Error =>
                MessageFramer.TryReadFrame(data, out _, out _, out _, out _),
            _ => false
        };
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            await _writer.DisposeAsync().ConfigureAwait(false);
        }
        finally
        {
            await _reader.DisposeAsync().ConfigureAwait(false);
        }
    }

    private static (StreamConnection Reader, StreamConnection Writer) CreateConnections(
        Stream input, Stream output, int maxFrameBytes)
    {
        StreamConnection? reader = null;
        try
        {
            reader = new StreamConnection(input, maxMessageSize: maxFrameBytes);
            var writer = new StreamConnection(output, maxMessageSize: maxFrameBytes);
            return (reader, writer);
        }
        catch
        {
            if (reader is not null)
            {
                DisposeSynchronously(reader);
            }
            else if (input is not null)
            {
                input.Dispose();
            }

            if (output is not null)
            {
                output.Dispose();
            }

            throw;
        }
    }

    private void DisposeConnections()
    {
        DisposeSynchronously(_writer);
        DisposeSynchronously(_reader);
    }

    private static void DisposeSynchronously(StreamConnection connection) =>
        connection.DisposeAsync().AsTask().GetAwaiter().GetResult();
}
