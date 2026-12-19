using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using DotBoxD.Services.Protocol;
using DotBoxD.Services.Transport;
using DotBoxD.Transports.Tcp;
using Xunit;

namespace DotBoxD.Services.Tests.Transport;

/// <summary>
/// Regression: the frame-read idle timeout restarts after every chunk, so a peer that declares a large frame
/// and then trickles one byte just inside each idle period held the rented frame buffer (up to the maximum
/// frame size) forever. Each read phase now also has a total deadline of
/// <see cref="FrameReadTimeoutSource.FrameDeadlineMultiplier"/> idle timeouts.
/// </summary>
public sealed class FrameReadTotalDeadlineRegressionTests
{
    private const int DeclaredFrameLength = 64 * 1024;
    private static readonly TimeSpan IdleTimeout = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan TrickleGap = TimeSpan.FromMilliseconds(40);
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task StreamConnection_aborts_a_frame_that_trickles_inside_the_idle_timeout()
    {
        await using var stream = new TrickleStream(Prefix());
        await using var connection = new StreamConnection(stream, ownsStream: false, frameReadIdleTimeout: IdleTimeout);

        var error = await Assert.ThrowsAsync<IOException>(() => connection.ReceiveAsync().WaitAsync(Guard));

        Assert.Contains("deadline", error.Message, StringComparison.Ordinal);
        Assert.InRange(stream.BodyBytesServed, 2, DeclaredFrameLength / 2);
    }

    [Fact]
    public async Task TcpConnection_aborts_a_frame_that_trickles_inside_the_idle_timeout()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var stop = new CancellationTokenSource();
        try
        {
            using var client = new TcpClient { NoDelay = true };
            var accept = listener.AcceptTcpClientAsync();
            await client.ConnectAsync((IPEndPoint)listener.LocalEndpoint).WaitAsync(Guard);
            await using var connection = new TcpConnection(await accept.WaitAsync(Guard), IdleTimeout);
            var clientStream = client.GetStream();
            await clientStream.WriteAsync(Prefix());
            var trickle = TrickleAsync(clientStream, stop.Token);

            await Assert.ThrowsAsync<IOException>(() => connection.ReceiveAsync().WaitAsync(Guard));

            await stop.CancelAsync();
            _ = await Record.ExceptionAsync(() => trickle);
        }
        finally
        {
            listener.Stop();
        }
    }

    private static byte[] Prefix()
    {
        var prefix = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(prefix, DeclaredFrameLength);
        return prefix;
    }

    private static async Task TrickleAsync(Stream stream, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            await Task.Delay(TrickleGap, cancellationToken);
            await stream.WriteAsync(new byte[1], cancellationToken);
        }
    }

    // Serves the length prefix, then one body byte per TrickleGap: always well inside the idle timeout.
    private sealed class TrickleStream(byte[] prefix) : Stream
    {
        private int _position;
        private int _bodyBytes;

        public int BodyBytesServed => Volatile.Read(ref _bodyBytes);

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (_position < prefix.Length)
            {
                var count = Math.Min(buffer.Length, prefix.Length - _position);
                prefix.AsSpan(_position, count).CopyTo(buffer.Span);
                _position += count;
                return count;
            }

            await Task.Delay(TrickleGap, cancellationToken).ConfigureAwait(false);
            buffer.Span[0] = 0;
            Interlocked.Increment(ref _bodyBytes);
            return 1;
        }

        public override int Read(byte[] buffer, int offset, int count)
            => ReadAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
