using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Threading.Channels;
using DotArena.Server;
using DotArena.Server.Plugins.Lifecycle;
using DotBoxD.Services.Buffers;
using DotBoxD.Services.Transport;

namespace DotArena.Tests.Server.Security;

/// <summary>The simulated ping delays every frame by half a ping without dropping, reordering or serializing them.</summary>
public sealed class SimulatedLinkTests
{
    private static readonly TimeSpan Ping = TimeSpan.FromMilliseconds(200);

    [Fact]
    public async Task Frames_arrive_in_order_after_half_a_ping_and_share_the_wait()
    {
        var pipe = new FakePipe();
        await using var link = SimulatedLink.Wrap(pipe, Ping);
        var started = Stopwatch.GetTimestamp();

        for (byte i = 1; i <= 50; i++)
        {
            pipe.FromWorker.Writer.TryWrite(Frame(i));
            await link.SendAsync(new[] { i });
        }

        for (byte i = 1; i <= 50; i++)
        {
            using var received = await link.ReceiveAsync();
            Assert.Equal(i, received.Span[0]);
            Assert.Equal(i, (await pipe.ToWorker.Reader.ReadAsync())[0]);
        }

        var elapsed = Stopwatch.GetElapsedTime(started);
        Assert.True(elapsed >= Ping / 2, $"took {elapsed.TotalMilliseconds} ms");
        // One after another, 50 frames would take 5 seconds.
        Assert.True(elapsed < TimeSpan.FromSeconds(4), $"took {elapsed.TotalMilliseconds} ms");
    }

    [Fact]
    public async Task Cancelled_receive_loses_no_frame()
    {
        var pipe = new FakePipe();
        await using var link = SimulatedLink.Wrap(pipe, TimeSpan.FromSeconds(4));
        pipe.FromWorker.Writer.TryWrite(Frame(7));
        using var early = new CancellationTokenSource();

        var receiving = link.ReceiveAsync(early.Token);
        await early.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => receiving);

        using var received = await link.ReceiveAsync();
        Assert.Equal(7, received.Span[0]);
    }

    [Fact]
    public async Task End_of_the_pipe_is_reported_after_the_frames_before_it()
    {
        var pipe = new FakePipe();
        await using var link = SimulatedLink.Wrap(pipe, TimeSpan.FromMilliseconds(20));
        pipe.FromWorker.Writer.TryWrite(Frame(1));
        pipe.FromWorker.Writer.TryWrite(Payload.Empty);

        using var last = await link.ReceiveAsync();
        using var end = await link.ReceiveAsync();

        Assert.Equal(1, last.Length);
        Assert.Equal(0, end.Length);
    }

    [Fact]
    public async Task Failure_of_the_pipe_reaches_the_receiver()
    {
        var pipe = new FakePipe();
        await using var link = SimulatedLink.Wrap(pipe, TimeSpan.FromMilliseconds(20));
        pipe.FromWorker.Writer.TryComplete(new InvalidDataException("over budget"));

        await Assert.ThrowsAsync<InvalidDataException>(() => link.ReceiveAsync());
    }

    [Fact]
    public async Task Failure_to_send_reaches_a_waiting_receiver()
    {
        var pipe = new FakePipe();
        await using var link = SimulatedLink.Wrap(pipe, TimeSpan.FromMilliseconds(20));
        var waiting = link.ReceiveAsync();
        pipe.ToWorker.Writer.TryComplete(new IOException("broken pipe"));

        await link.SendAsync(new byte[] { 1 });

        var failure = await Assert.ThrowsAnyAsync<Exception>(() => waiting.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Contains("broken pipe", failure.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_flood_of_large_frames_stays_in_the_pipe()
    {
        const int FrameBytes = 1024 * 1024;
        const int Frames = 40;
        var most = (int)(SimulatedLink.MaxBytesToHost / FrameBytes);
        var pipe = new FakePipe();
        await using var link = SimulatedLink.Wrap(pipe, TimeSpan.FromMilliseconds(20));
        for (var i = 0; i < Frames; i++)
        {
            pipe.FromWorker.Writer.TryWrite(Payload.Rent(FrameBytes));
        }

        for (var i = 0; pipe.FromWorker.Reader.Count > Frames - most && i < 1_000; i++)
        {
            await Task.Delay(10);
        }

        // Time for the link to take more, if nothing stopped it.
        await Task.Delay(TimeSpan.FromMilliseconds(200));
        Assert.Equal(Frames - most, pipe.FromWorker.Reader.Count);

        for (var i = 0; i < Frames; i++)
        {
            using var received = await link.ReceiveAsync().WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(FrameBytes, received.Length);
        }
    }

    [Fact]
    public async Task Disposing_closes_the_pipe_and_ends_a_waiting_receive()
    {
        var pipe = new FakePipe();
        var link = SimulatedLink.Wrap(pipe, Ping);
        var waiting = link.ReceiveAsync();

        await link.DisposeAsync();

        Assert.True(pipe.Disposed);
        await Assert.ThrowsAnyAsync<Exception>(() => waiting).WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public void Without_a_ping_the_pipe_is_used_directly()
    {
        var pipe = new FakePipe();

        Assert.Same(pipe, SimulatedLink.Wrap(pipe, new DotArenaOptions().SimulatedPing));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(201)]
    public void Ping_out_of_range_is_refused(int milliseconds)
        => Assert.Throws<InvalidOperationException>(() => new DotArenaOptions { SimulatedPingMs = milliseconds }.SimulatedPing);

    private static Payload Frame(byte content)
    {
        var frame = Payload.Rent(1);
        frame.Memory.Span[0] = content;
        return frame;
    }

    private sealed class FakePipe : IRpcChannel
    {
        public Channel<Payload> FromWorker { get; } = Channel.CreateUnbounded<Payload>();

        public Channel<byte[]> ToWorker { get; } = Channel.CreateUnbounded<byte[]>();

        public bool Disposed { get; private set; }

        public bool IsConnected => !Disposed;

        public string RemoteEndpoint => "fake";

        public async Task SendAsync(ReadOnlyMemory<byte> data, CancellationToken ct = default)
            => await ToWorker.Writer.WriteAsync(data.ToArray(), ct);

        public async Task<Payload> ReceiveAsync(CancellationToken ct = default)
        {
            try
            {
                return await FromWorker.Reader.ReadAsync(ct);
            }
            catch (ChannelClosedException ex) when (ex.InnerException is { } failure)
            {
                ExceptionDispatchInfo.Throw(failure);
                throw;
            }
        }

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return ValueTask.CompletedTask;
        }
    }
}
