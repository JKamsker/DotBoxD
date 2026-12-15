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
    public void Isolation_off_starts_plain_workers()
    {
        var isolation = WorkerIsolation.Create(WorkerIsolationMode.Off);

        Assert.Null(isolation.Supervisor);
        Assert.StartsWith("off", isolation.Status, StringComparison.Ordinal);
    }

    [Fact]
    public void Isolation_auto_uses_the_os_sandbox_where_the_platform_has_one()
    {
        var isolation = WorkerIsolation.Create(WorkerIsolationMode.Auto);
        var available = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 16299) ||
            (OperatingSystem.IsLinux() && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DOTBOXD_WORKER_CGROUP_PARENT")));

        Assert.Equal(available, isolation.Supervisor is not null);
        Assert.StartsWith(available ? "on" : "unavailable", isolation.Status, StringComparison.Ordinal);
    }

    [Fact]
    public void Isolation_required_fails_closed_without_a_sandbox()
    {
        var available = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 16299) ||
            (OperatingSystem.IsLinux() && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DOTBOXD_WORKER_CGROUP_PARENT")));
        if (available)
        {
            Assert.NotNull(WorkerIsolation.Create(WorkerIsolationMode.Required).Supervisor);
        }
        else
        {
            Assert.Throws<DotBoxD.Isolation.WorkerIsolationUnavailableException>(() => WorkerIsolation.Create(WorkerIsolationMode.Required));
        }
    }
}
