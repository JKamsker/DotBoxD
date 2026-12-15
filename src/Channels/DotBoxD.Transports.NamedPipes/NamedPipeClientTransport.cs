using System.IO.Pipes;
using DotBoxD.Services.Protocol;
using DotBoxD.Services.Transport;

namespace DotBoxD.Transports.NamedPipes;

/// <summary>
/// Client transport for connecting to a DotBoxD server over a named pipe.
/// The message size limit must be between <see cref="MessageFramer.HeaderSize"/> and
/// <see cref="MessageFramer.MaxMessageSize"/> bytes, inclusive.
/// </summary>
public sealed class NamedPipeClientTransport : ITransport
{
    /// <summary>
    /// Default idle timeout applied to client connections' frame reads.
    /// Mirrors <see cref="NamedPipeServerTransport.DefaultFrameReadIdleTimeout"/>.
    /// </summary>
    public static readonly TimeSpan DefaultFrameReadIdleTimeout = NamedPipeServerTransport.DefaultFrameReadIdleTimeout;

    private readonly string _serverName;
    private readonly string _pipeName;
    private readonly int _maxMessageSize;
    private NamedPipeClientStream? _stream;
    private StreamConnection? _connection;
    private CancellationTokenSource? _connectCts;
    private int _connecting;
    private int _disposed;

    public NamedPipeClientTransport(string pipeName, int maxMessageSize = MessageFramer.MaxMessageSize)
        : this(".", pipeName, maxMessageSize)
    {
    }

    public NamedPipeClientTransport(
        string serverName,
        string pipeName,
        int maxMessageSize = MessageFramer.MaxMessageSize)
    {
        _serverName = ValidateName(serverName, nameof(serverName));
        _pipeName = ValidateName(pipeName, nameof(pipeName));
        _maxMessageSize = ValidateMaxMessageSize(maxMessageSize);
    }

    /// <summary>
    /// Idle timeout applied to the client connection's frame reads.
    /// <see langword="null"/> uses <see cref="DefaultFrameReadIdleTimeout"/>;
    /// <see cref="Timeout.InfiniteTimeSpan"/> disables it. See <see cref="StreamConnection"/>.
    /// </summary>
    public TimeSpan? FrameReadIdleTimeout { get; init; }

    public IRpcChannel? Connection => _connection;

    public bool IsConnected => _connection?.IsConnected ?? false;

    public async Task ConnectAsync(CancellationToken ct = default)
    {
        ThrowIfDisposed();
        ct.ThrowIfCancellationRequested();
        if (Interlocked.CompareExchange(ref _connecting, 1, 0) != 0)
        {
            throw new InvalidOperationException("Connect already in progress.");
        }

        try
        {
            await ClearDisconnectedConnectionAsync().ConfigureAwait(false);

            if (_connection is not null)
            {
                throw new InvalidOperationException("Already connected.");
            }

            var stream = new NamedPipeClientStream(
                _serverName,
                _pipeName,
                PipeDirection.InOut,
                // CurrentUserOnly: refuse a server end owned by another user that squats the name.
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            var connectCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            _stream = stream;
            _connectCts = connectCts;
            try
            {
                if (Volatile.Read(ref _disposed) != 0)
                {
                    throw new ObjectDisposedException(nameof(NamedPipeClientTransport));
                }

                await stream.ConnectAsync(connectCts.Token).ConfigureAwait(false);
                _connection = new StreamConnection(
                    stream,
                    RemoteEndpoint,
                    ownsStream: true,
                    _maxMessageSize,
                    FrameReadIdleTimeout ?? DefaultFrameReadIdleTimeout);
            }
            catch
            {
                if (ReferenceEquals(_stream, stream))
                {
                    _stream = null;
                }

                stream.Dispose();
                throw;
            }
            finally
            {
                if (ReferenceEquals(_connectCts, connectCts))
                {
                    _connectCts = null;
                }

                connectCts.Dispose();
            }

            // Test seam (null/no-op in production): lets a test deterministically interleave DisposeAsync
            // between the _connection publication above and the disposed re-check below.
            var publishedHook = _onConnectionPublishedForTest;
            if (publishedHook is not null)
            {
                await publishedHook().ConfigureAwait(false);
            }

            // Full store-load fence so the _stream/_connection publication above is globally visible before
            // _disposed is read. Without it an x86/x64 store-buffer (Dekker) interleaving could let this read
            // miss a concurrent DisposeAsync while that DisposeAsync misses _connection, leaking the pipe.
            Interlocked.MemoryBarrier();

            // Close the window where DisposeAsync ran during the connect and observed null fields: tear
            // down the connection we just published so it (and its owned stream) cannot outlive a disposed
            // transport. Mirrors TcpTransport.ConnectAsync.
            if (Volatile.Read(ref _disposed) != 0)
            {
                var connection = _connection;
                if (connection is not null)
                {
                    await connection.DisposeAsync().ConfigureAwait(false);
                }

                _connection = null;
                _stream = null;
                throw new ObjectDisposedException(nameof(NamedPipeClientTransport));
            }
        }
        finally
        {
            Volatile.Write(ref _connecting, 0);
        }
    }

    /// <summary>
    /// Test-only seam invoked once after <see cref="_connection"/> is published and before the disposed
    /// re-check, so a test can deterministically interleave <see cref="DisposeAsync"/> there. Never set
    /// in production.
    /// </summary>
    internal Func<Task>? _onConnectionPublishedForTest;

    private async ValueTask ClearDisconnectedConnectionAsync()
    {
        var connection = _connection;
        if (connection is null || connection.IsConnected)
        {
            return;
        }

        var stream = _stream;
        await connection.DisposeAsync().ConfigureAwait(false);
        if (ReferenceEquals(_connection, connection))
        {
            _connection = null;
        }

        if (ReferenceEquals(_stream, stream))
        {
            stream?.Dispose();
            _stream = null;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        try
        {
            _connectCts?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // ConnectAsync can finish and dispose the linked CTS while DisposeAsync is starting.
        }

        var connection = _connection;
        if (connection is not null)
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            _connection = null;
        }
        else
        {
            _stream?.Dispose();
        }

        _stream = null;
    }

    private string RemoteEndpoint => $"pipe://{_serverName}/{_pipeName}";

    private void ThrowIfDisposed()
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            throw new ObjectDisposedException(nameof(NamedPipeClientTransport));
        }
    }

    private static string ValidateName(string value, string parameterName)
    {
        if (value is null)
        {
            throw new ArgumentNullException(parameterName);
        }

        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("Value cannot be null, empty, or whitespace.", parameterName);
        }

        return value;
    }

    private static int ValidateMaxMessageSize(int maxMessageSize)
    {
        if (maxMessageSize < MessageFramer.HeaderSize || maxMessageSize > MessageFramer.MaxMessageSize)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxMessageSize),
                maxMessageSize,
                $"Maximum message size must be between {MessageFramer.HeaderSize} and {MessageFramer.MaxMessageSize} bytes.");
        }

        return maxMessageSize;
    }
}
