using DotArena.Server;
using DotArena.Server.Game;
using DotArena.Server.Plugins.Lifecycle;
using DotArena.Tests.Engine.TestSupport;
using DotBoxD.Isolation;

namespace DotArena.Tests.Server.Security;

// The isolation mode is settled once, at startup, and a plugin can never turn a failed sandboxed launch into a plain
// (unsandboxed) worker.
public sealed class WorkerIsolationModeTests
{
    [Fact]
    public void Required_is_the_default()
        => Assert.Equal(WorkerIsolationMode.Required, new DotArenaOptions().WorkerIsolation);

    [Fact]
    public void Off_starts_plain_workers_without_asking_the_backend()
    {
        var isolation = WorkerIsolation.Create(WorkerIsolationMode.Off, () => throw new InvalidOperationException("not asked"), null);

        Assert.Null(isolation.Supervisor);
        Assert.StartsWith("off", isolation.Status, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(WorkerIsolationMode.Auto)]
    [InlineData(WorkerIsolationMode.Required)]
    public void A_machine_that_passes_the_preflight_always_sandboxes(WorkerIsolationMode mode)
    {
        var isolation = WorkerIsolation.Create(mode, () => new FakeBackend(supported: true), "/sys/fs/cgroup/test");

        Assert.NotNull(isolation.Supervisor);
        Assert.StartsWith("on", isolation.Status, StringComparison.Ordinal);
    }

    [Fact]
    public void Required_refuses_to_start_when_the_preflight_fails()
        => Assert.Throws<WorkerIsolationUnavailableException>(
            () => WorkerIsolation.Create(WorkerIsolationMode.Required, () => new FakeBackend(supported: false), "/sys/fs/cgroup/test"));

    [Fact]
    public void Auto_without_a_sandbox_says_so()
    {
        var isolation = WorkerIsolation.Create(WorkerIsolationMode.Auto, () => new FakeBackend(supported: false), "/sys/fs/cgroup/test");

        Assert.Null(isolation.Supervisor);
        Assert.StartsWith("unavailable", isolation.Status, StringComparison.Ordinal);
    }

    [Fact]
    public void Linux_without_a_cgroup_parent_fails_the_preflight()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        Assert.Throws<WorkerIsolationUnavailableException>(
            () => WorkerIsolation.Create(WorkerIsolationMode.Required, () => new FakeBackend(supported: true), cgroupParent: null));
    }

    [Theory]
    [InlineData(WorkerIsolationMode.Auto)]
    [InlineData(WorkerIsolationMode.Required)]
    public async Task A_failed_sandboxed_launch_is_never_retried_as_a_plain_process(WorkerIsolationMode mode)
    {
        await using var runtime = new ArenaRuntime(ArenaHarness.Quiet, new DotArenaOptions
        {
            AutoStartPlugins = false,
            WorkerIsolation = WorkerIsolationMode.Off,
            Bots = new(StringComparer.Ordinal)
        });
        var backend = new FakeBackend(supported: true);
        var isolation = WorkerIsolation.Create(mode, () => backend, "/sys/fs/cgroup/test");
        var context = new PluginHostContext(
            runtime.Server, runtime.Index, runtime.Services, runtime.Panels, runtime.Limits, runtime.Metrics, runtime.Gate, isolation, runtime.Owners);
        var plugin = new PluginSupervisor(context, new PluginDefinition("perks", "unused", typeof(WorkerIsolationModeTests).Assembly.Location, []));

        await Assert.ThrowsAsync<WorkerLaunchException>(plugin.StartAsync);

        // One retry, and both attempts went to the sandbox backend: no plain process was started.
        Assert.Equal(2, backend.Launches);
        Assert.NotEqual(PluginState.Running, plugin.State);
        Assert.NotEqual(PluginState.Starting, plugin.State);
        Assert.Null(plugin.ProcessId);
        Assert.Null(plugin.Isolated);
    }

    // A backend whose preflight answer is fixed and whose launches always fail, as a hostile plugin could arrange.
    private sealed class FakeBackend(bool supported) : IWorkerIsolationBackend
    {
        public int Launches { get; private set; }

        public bool IsSupported(IsolationProfile profile) => supported;

        public ValueTask<WorkerProcess> LaunchAsync(WorkerLaunchRequest request, IsolationProfile profile, CancellationToken cancellationToken = default)
        {
            Launches++;
            return ValueTask.FromException<WorkerProcess>(new WorkerLaunchException("sandboxed startup failed"));
        }
    }
}
