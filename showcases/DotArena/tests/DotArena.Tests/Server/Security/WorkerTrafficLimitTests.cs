using System.Diagnostics;
using DotArena.Server.Operator;
using DotArena.Server.Plugins.Hosting;
using DotArena.Server.Plugins.Lifecycle;
using DotBoxD.Services.Buffers;
using DotBoxD.Services.Transport;

namespace DotArena.Tests.Server.Security;

// What a worker sends is paced before it is decoded: every frame costs a decode and a dispatch, and a byte can
// decode into a host object. A worker over its budget is slowed down, not served at whatever rate it chooses.
public sealed class WorkerTrafficLimitTests
{
    [Fact]
    public async Task A_worker_within_its_budget_is_not_slowed()
    {
        var counters = new ArenaMetrics().For("calm");
        var faults = new List<string>();
        var channel = await AcceptAsync(new ArenaLimits(), counters, faults, frames: 50, frameBytes: 1024);

        await DrainAsync(channel, 50);

        Assert.Empty(faults);
        Assert.Equal(0, counters.ThrottledTicks);
    }

    [Fact]
    public async Task A_worker_sending_too_many_frames_is_slowed_to_its_budget()
    {
        var counters = new ArenaMetrics().For("chatty");
        var faults = new List<string>();
        var limits = new ArenaLimits { WorkerFramesPerSecond = 100 };
        var channel = await AcceptAsync(limits, counters, faults, frames: 150, frameBytes: 16);

        var elapsed = await DrainAsync(channel, 150);

        // 100 frames are the burst; the other 50 take half a second.
        Assert.True(elapsed >= TimeSpan.FromMilliseconds(400), $"took {elapsed.TotalMilliseconds} ms");
        Assert.True(counters.ThrottledTicks > 0);
        Assert.Single(faults, f => f.Contains("slowed down", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_worker_sending_too_many_bytes_is_slowed_to_its_budget()
    {
        var counters = new ArenaMetrics().For("bulky");
        var faults = new List<string>();
        var limits = new ArenaLimits { WorkerBytesPerSecond = 64 * 1024, WorkerBurstBytes = 64 * 1024 };
        var channel = await AcceptAsync(limits, counters, faults, frames: 3, frameBytes: 32 * 1024);

        var elapsed = await DrainAsync(channel, 3);

        Assert.True(elapsed >= TimeSpan.FromMilliseconds(400), $"took {elapsed.TotalMilliseconds} ms");
        Assert.NotEmpty(faults);
    }

    [Fact]
    public void A_full_set_of_installs_fits_in_one_burst()
    {
        var limits = new ArenaLimits();

        Assert.True(limits.WorkerBurstBytes >= limits.MaxPackageChars * 4 * limits.MaxKernelsPerSession);
    }

    private static async Task<TimeSpan> DrainAsync(IRpcChannel channel, int frames)
    {
        var watch = Stopwatch.StartNew();
        for (var i = 0; i < frames; i++)
        {
            using var payload = await channel.ReceiveAsync();
            Assert.True(payload.Length > 0);
        }

        return watch.Elapsed;
    }

    private static Task<IRpcChannel> AcceptAsync(ArenaLimits limits, PluginCounters counters, List<string> faults, int frames, int frameBytes)
        => new CountingServerTransport(new FakeServerTransport(new FakeChannel(frames, frameBytes)), counters, limits, faults.Add)
            .AcceptAsync();

    private sealed class FakeServerTransport(IRpcChannel channel) : IServerTransport
    {
        public Task StartAsync(CancellationToken ct = default) => Task.CompletedTask;

        public Task<IRpcChannel> AcceptAsync(CancellationToken ct = default) => Task.FromResult(channel);

        public Task StopAsync(CancellationToken ct = default) => Task.CompletedTask;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class FakeChannel(int frames, int frameBytes) : IRpcChannel
    {
        private int _left = frames;

        public bool IsConnected => _left > 0;

        public string RemoteEndpoint => "fake";

        public Task SendAsync(ReadOnlyMemory<byte> data, CancellationToken ct = default) => Task.CompletedTask;

        public Task<Payload> ReceiveAsync(CancellationToken ct = default)
            => Task.FromResult(_left-- > 0 ? Payload.Rent(frameBytes) : Payload.Empty);

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
