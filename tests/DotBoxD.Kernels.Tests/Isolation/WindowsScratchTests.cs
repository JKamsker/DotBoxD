using System.Runtime.Versioning;
using DotBoxD.Isolation;
using static DotBoxD.Kernels.Tests.Isolation.WindowsWorkers;

namespace DotBoxD.Kernels.Tests.Isolation;

/// <summary>
/// <see cref="IsolationProfile.MaxScratchBytes"/> against an uncooperative worker writing into its own AppContainer
/// data folder: %TEMP%, %LOCALAPPDATA% (the AC folder) and the package folder above it. CI's check that no
/// AppContainer profile is left behind also covers deleting the profiles whose folders these tests made read-only.
/// </summary>
[Collection(WindowsIsolationCollection.Name)]
[SupportedOSPlatform("windows10.0.16299")]
public sealed class WindowsScratchTests(WindowsPrivateRuntime runtime)
{
    private const long MiB = 1024 * 1024;

    [WindowsFact]
    public async Task WithoutACapTheWorkerCanWriteItsTemp()
    {
        // The premise of the tests below: Windows gives the package SID full control of its data folder.
        var (exitCode, output) = await ScratchProbeAsync(null, "fill", "temp", "2");

        Assert.True(exitCode == 0, output);
        Assert.Contains("written=2", output, StringComparison.Ordinal);
    }

    [WindowsFact]
    public async Task ZeroCapLeavesTheWorkerNowhereToWrite()
    {
        // The .NET runtime starts without anywhere to write.
        Assert.Equal((0, "probe-ok"), Trimmed(await ScratchProbeAsync(0, "echo")));
        foreach (var where in new[] { "temp", "profile", "package" })
        {
            var (exitCode, output) = await ScratchProbeAsync(0, "fill", where, "1");

            Assert.True(exitCode == 1, $"{where}: exit {exitCode}: {output}");
            Assert.Contains("denied: UnauthorizedAccessException", output, StringComparison.Ordinal);
            Assert.DoesNotContain("written=", output, StringComparison.Ordinal);
        }
    }

    [WindowsFact]
    public async Task PositiveCapIsRefusedBecauseWindowsCannotEnforceIt()
    {
        var backend = new WindowsAppContainerBackend();
        Assert.False(backend.IsSupported(new IsolationProfile("scratch") { MaxScratchBytes = MiB }));
        Assert.True(backend.IsSupported(new IsolationProfile("scratch") { MaxScratchBytes = 0 }));

        await Assert.ThrowsAsync<WorkerIsolationUnavailableException>(() => ScratchProbeAsync(MiB, "echo"));
    }

    [WindowsFact]
    public async Task NegativeCapIsRejectedBeforeAnythingIsCreated()
        => await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => ScratchProbeAsync(-1, "echo"));

    private static (int ExitCode, string Output) Trimmed((int ExitCode, string Output) result)
        => (result.ExitCode, result.Output.Trim());

    private Task<(int ExitCode, string Output)> ScratchProbeAsync(long? maxScratchBytes, params string[] arguments)
        => RunAsync(runtime.Dotnet, [runtime.Probe, .. arguments], [runtime.Root], maxProcesses: 4, maxScratchBytes: maxScratchBytes);
}
