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

    /// <summary>Creates a channel that owns both streams. A failed construction disposes them.</summary>
    public WorkerRpcChannel(Stream input, Stream output,
        int maxFrameBytes = WorkerIpcProtocol.DefaultMaxFrameBytes, int maxFramesPerSecond = 128)
    {
        try
        {
            ValidateLimits(maxFrameBytes, maxFramesPerSecond);
            _maxFramesPerSecond = maxFramesPerSecond;
            // The pipes are private and opened once, so a quiet period must not close them; the worker's
            // lifetime bounds a stalled frame.
            _reader = new StreamConnection(input, maxMessageSize: maxFrameBytes, frameReadIdleTimeout: Timeout.InfiniteTimeSpan);
            _writer = new StreamConnection(output, maxMessageSize: maxFrameBytes, frameReadIdleTimeout: Timeout.InfiniteTimeSpan);
        }
        catch
        {
            DisposeAfterValidationFailure(output);
            DisposeAfterValidationFailure(input);
            throw;
        }
    }

    internal static void ValidateLimits(int maxFrameBytes, int maxFramesPerSecond)
    {
        if (maxFrameBytes < MessageFramer.HeaderSize || maxFrameBytes > MessageFramer.MaxMessageSize)
        {
            throw new ArgumentOutOfRangeException(nameof(maxFrameBytes), maxFrameBytes, "The frame size is outside the supported range.");
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxFramesPerSecond);
    }

    /// <summary>Creates a channel that carries the host session it was authenticated for.</summary>
    public WorkerRpcChannel(Stream input, Stream output, CapabilitySession authenticatedSession,
        int maxFrameBytes = WorkerIpcProtocol.DefaultMaxFrameBytes, int maxFramesPerSecond = 128)
        : this(input, output, maxFrameBytes, maxFramesPerSecond)
    {
        if (authenticatedSession is null)
        {
            DisposeAfterValidationFailure(output);
            DisposeAfterValidationFailure(input);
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
            await DisposeAfterProtocolFailureAsync().ConfigureAwait(false);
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
            await DisposeAfterProtocolFailureAsync().ConfigureAwait(false);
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

    private static void DisposeAfterValidationFailure(Stream? stream)
    {
        try
        {
            stream?.Dispose();
        }
        catch
        {
            // Preserve the caller-facing validation failure when cleanup also fails.
        }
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

    private async ValueTask DisposeAfterProtocolFailureAsync()
    {
        try
        {
            await DisposeAsync().ConfigureAwait(false);
        }
        catch
        {
            // A cleanup failure must not replace the detected protocol violation.
        }
    }
}
