using DotArena.Server.Operator;
using DotArena.Server.Plugins.Lifecycle;

namespace DotArena.Tests.Server.Security;

// Cheap direct world calls and the worker process itself are bounded too: their host time feeds the cost guard,
// and the worker runs in the OS sandbox when the machine has one.
public sealed class WorkerContainmentTests
{
    [Fact]
    public async Task Direct_world_calls_charge_their_host_time_to_the_calling_plugin()
    {
        var fixture = await ServerFixture.CreateAsync(("a", 100, 100, 100), ("b", 120, 100, 100));
        var world = fixture.RpcWorld("perks", ServerFixture.AllPublic);
        var before = fixture.Metrics.For("perks").HostCallTicks;

        for (var i = 0; i < 200; i++)
        {
            await world.Dots.NearbyAsync("a", 500);
        }

        Assert.True(fixture.Metrics.For("perks").HostCallTicks > before);
        Assert.Equal(0, fixture.Metrics.For("bots").HostCallTicks);
    }

    [Fact]
    public async Task Denied_world_calls_are_not_run_and_not_charged()
    {
        var fixture = await ServerFixture.CreateAsync(("a", 100, 100, 100));
        var world = fixture.RpcWorld("perks");

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => world.Dots.NearbyAsync("a", 500).AsTask());
        Assert.Equal(0, fixture.Metrics.For("perks").HostCallTicks);
    }

    [Fact]
    public void Isolated_workers_get_no_writable_storage_by_default()
    {
        // IsolationProfile.MaxScratchBytes = 0: a read-only /tmp on Linux and a read-only AppContainer data folder on
        // Windows, so a worker cannot fill the host's disk. The smoke run proves the workers start that way.
        Assert.Equal(0, new DotArena.Server.Plugins.Hosting.ArenaLimits().WorkerScratchBytes);
    }

    [Fact]
    public void Plugin_connections_keep_dotboxds_untrusted_peer_limits()
    {
        // Passing options replaces DotBoxD's plugin profile, so the host derives its options from that profile.
        var options = PluginPeerOptions.Create("perks", new ArenaMetrics());
        var profile = DotBoxD.Pushdown.Services.PluginPeerOptions.CreateDefault();

        Assert.Equal(profile.MaxInboundDecodedElements, options.MaxInboundDecodedElements);
        Assert.Equal(profile.MaxProtocolErrorsPerSecond, options.MaxProtocolErrorsPerSecond);
        Assert.Equal(profile.InboundDrainTimeout, options.InboundDrainTimeout);
        Assert.Equal(profile.MaxInboundStreamBufferedBytes, options.MaxInboundStreamBufferedBytes);
        Assert.Equal(profile.MaxInboundStreamsPerPeer, options.MaxInboundStreamsPerPeer);
        Assert.False(options.DisableInboundRequestCancellation);
        Assert.Equal(1, options.MaxAcceptedPeers);
    }
}
