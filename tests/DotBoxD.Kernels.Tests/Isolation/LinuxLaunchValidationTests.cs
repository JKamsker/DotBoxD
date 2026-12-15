using DotBoxD.Isolation;
using static DotBoxD.Kernels.Tests.Isolation.LinuxWorkerEnvironment;

namespace DotBoxD.Kernels.Tests.Isolation;

/// <summary>Launch requests the Linux backend must refuse before any worker code runs.</summary>
public sealed class LinuxLaunchValidationTests
{
    // Validation-only backend. Every test here fails before a cgroup would be needed.
    private static readonly LinuxBubblewrapBackend Backend = new(new LinuxBubblewrapOptions { AllowPerProcessLimitsOnly = true });

    [LinuxWorkerFact(RequiresCgroup = false)]
    public async Task MissingCgroupConfigurationFailsClosed()
    {
        var error = await Assert.ThrowsAsync<WorkerIsolationUnavailableException>(
            () => new LinuxBubblewrapBackend().LaunchAsync(Shell("exit 0"), ShellProfile(TimeSpan.FromSeconds(5))).AsTask());
        Assert.Contains("CgroupParentPath", error.Message, StringComparison.Ordinal);

        var notACgroup = Directory.CreateTempSubdirectory("dotboxd-not-a-cgroup-");
        try
        {
            var backend = new LinuxBubblewrapBackend(new LinuxBubblewrapOptions { CgroupParentPath = notACgroup.FullName });
            await Assert.ThrowsAsync<WorkerIsolationUnavailableException>(
                () => backend.LaunchAsync(Shell("exit 0"), ShellProfile(TimeSpan.FromSeconds(5))).AsTask());
        }
        finally
        {
            notACgroup.Delete();
        }
    }

    [LinuxWorkerFact(RequiresCgroup = false)]
    public async Task PerProcessLimitsOnlyIsAnExplicitOptOut()
    {
        await using var worker = await Backend.LaunchAsync(Shell("exit 3"), ShellProfile(TimeSpan.FromSeconds(5)));
        Assert.Equal(3, await worker.WaitForExitAsync());
    }

    [LinuxWorkerFact(RequiresCgroup = false)]
    public async Task DisablingNetworkIsolationIsRejected()
    {
        var profile = ShellProfile(TimeSpan.FromSeconds(5)) with { RequireNetworkIsolation = false };
        Assert.False(Backend.IsSupported(profile));
        await Assert.ThrowsAsync<WorkerIsolationUnavailableException>(() => Backend.LaunchAsync(Shell("exit 0"), profile).AsTask());
    }

    [LinuxWorkerFact(RequiresCgroup = false)]
    public async Task ReservedHostPathsAreRejected()
    {
        var home = Environment.GetEnvironmentVariable("HOME") ?? "/root";
        foreach (var path in new[] { "/", "/etc", "/home", "/tmp", "/var", "/var/lib", "/run", home, Path.Combine(home, ".ssh") })
        {
            await AssertRejectedAsync(Profile([path]));
            await AssertRejectedAsync(Profile([], [path]));
        }
    }

    [LinuxWorkerFact(RequiresCgroup = false)]
    public async Task SymlinkedMountSourcesAreRejected()
    {
        var root = Directory.CreateTempSubdirectory("dotboxd-links-");
        try
        {
            var target = root.CreateSubdirectory("target");
            target.CreateSubdirectory("inner");
            var link = Path.Combine(root.FullName, "link");
            Directory.CreateSymbolicLink(link, target.FullName);

            await AssertRejectedAsync(Profile([link]));
            await AssertRejectedAsync(Profile([Path.Combine(link, "inner")]));
            await AssertRejectedAsync(Profile([], [link]));
            // Merged-/usr systems link /bin to /usr/bin. Hosts must pass the resolved path.
            if (new DirectoryInfo("/bin").LinkTarget is not null)
                await AssertRejectedAsync(Profile(["/bin"]));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [LinuxWorkerFact(RequiresCgroup = false)]
    public async Task ReadMountsInsideWritableMountsAreRejected()
    {
        var root = Directory.CreateTempSubdirectory("dotboxd-overlap-");
        try
        {
            var inner = root.CreateSubdirectory("inner").FullName;
            await AssertRejectedAsync(Profile([inner], [root.FullName]));
            await AssertRejectedAsync(Profile([root.FullName], [root.FullName]));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    private static IsolationProfile Profile(string[] reads, string[]? writes = null) =>
        new("validation", AllowedReadPaths: ["/usr/bin", .. reads], AllowedWritePaths: writes, MaxLifetime: TimeSpan.FromSeconds(5))
        {
            RequireAuthenticatedIpc = false
        };

    private static async Task AssertRejectedAsync(IsolationProfile profile)
    {
        var error = await Record.ExceptionAsync(() => Backend.LaunchAsync(Shell("exit 0"), profile).AsTask());
        Assert.True(error is WorkerLaunchException, $"Expected a launch rejection, got {error?.GetType().Name ?? "a running worker"}.");
    }
}
