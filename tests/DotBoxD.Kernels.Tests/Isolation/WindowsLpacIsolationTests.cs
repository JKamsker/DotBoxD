using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using DotBoxD.Isolation;
using static DotBoxD.Kernels.Tests.Isolation.WindowsWorkers;

namespace DotBoxD.Kernels.Tests.Isolation;

/// <summary>Real OS enforcement against an uncooperative worker under the default LPAC token.</summary>
[Collection(WindowsIsolationCollection.Name)]
[SupportedOSPlatform("windows10.0.16299")]
public sealed class WindowsLpacIsolationTests(WindowsPrivateRuntime runtime)
{
    private static readonly WindowsAppContainerOptions Standard = new() { UseLessPrivilegedAppContainer = false };
    private static readonly SecurityIdentifier AllApplicationPackages = new("S-1-15-2-1");

    [WindowsFact]
    public async Task LpacWorkerCannotReadAFileGrantedOnlyToAllApplicationPackages()
    {
        var root = Directory.CreateTempSubdirectory("dotboxd-aap-");
        try
        {
            var file = new FileInfo(Path.Combine(root.FullName, "aap-only.txt"));
            await File.WriteAllTextAsync(file.FullName, "aap-sentinel");
            var security = new FileSecurity();
            security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            security.AddAccessRule(new FileSystemAccessRule(
                WindowsIdentity.GetCurrent().User!, FileSystemRights.FullControl, AccessControlType.Allow));
            security.AddAccessRule(new FileSystemAccessRule(
                AllApplicationPackages, FileSystemRights.ReadAndExecute, AccessControlType.Allow));
            file.SetAccessControl(security);

            // The file is not granted to the worker at all; only ALL APPLICATION PACKAGES can read it.
            var (lpacExit, lpacOutput) = await ProbeAsync(runtime, null, "read", file.FullName);
            Assert.Equal(1, lpacExit);
            Assert.DoesNotContain("aap-sentinel", lpacOutput, StringComparison.Ordinal);
            var (exitCode, output) = await ProbeAsync(runtime, Standard, "read", file.FullName);
            Assert.Equal(0, exitCode);
            Assert.Contains("aap-sentinel", output, StringComparison.Ordinal);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [WindowsFact]
    public async Task LpacWorkerCannotReadMachineSoftwareKeysGrantedToAllApplicationPackages()
    {
        const string key = @"SOFTWARE\Microsoft\Windows\CurrentVersion";
        Assert.Equal(1, (await ProbeAsync(runtime, null, "registry", key)).ExitCode);
        Assert.Equal(0, (await ProbeAsync(runtime, Standard, "registry", key)).ExitCode);
    }

    [WindowsFact]
    public async Task DotnetWorkerStartsUnderLpacWithoutCapabilitiesAndTalksOverStdio()
    {
        await using var worker = await LaunchAsync(runtime.Dotnet, [runtime.Probe, "stdio"], [runtime.Root], maxProcesses: 4);
        await using (var input = new StreamWriter(worker.StandardInput) { AutoFlush = true })
        {
            await input.WriteLineAsync("ping");
        }

        using var output = new StreamReader(worker.StandardOutput);
        Assert.Equal("echo:ping", (await output.ReadToEndAsync()).Trim());
        Assert.Equal(0, await worker.WaitForExitAsync());
    }

    [WindowsFact]
    public async Task WorkerCannotReadTheClipboardAndRunsOnAPrivateDesktop()
    {
        Assert.Equal(1, (await ProbeAsync(runtime, null, "clipboard")).ExitCode);
        var (exitCode, desktop) = await ProbeAsync(runtime, null, "desktop");
        Assert.Equal(0, exitCode);
        Assert.StartsWith("DotBoxD-", desktop.Trim(), StringComparison.Ordinal);
        Assert.NotEqual("Default", desktop.Trim());
    }

    [WindowsFact]
    public async Task WorkerCannotReachIPv6LoopbackExternalAddressesOrDns()
    {
        using var listener = new TcpListener(IPAddress.IPv6Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port.ToString(CultureInfo.InvariantCulture);
        Assert.Equal(1, (await ProbeAsync(runtime, null, "connect", "::1", port)).ExitCode);
        Assert.False(listener.Pending());
        Assert.Equal(1, (await ProbeAsync(runtime, null, "connect", "1.1.1.1", "443")).ExitCode);
        Assert.Equal(1, (await ProbeAsync(runtime, null, "dns", "example.com")).ExitCode);
        var curl = WindowsWorkerIsolationTests.Curl;
        var (curlExit, _) = await RunAsync(curl, ["--max-time", "3", "http://example.com/"], [curl]);
        Assert.NotEqual(0, curlExit);
    }

    [WindowsFact]
    public async Task KernelHeavyLoopIsKilledByTheTotalCpuLimit()
    {
        var elapsed = Stopwatch.StartNew();
        var (exitCode, _) = await RunAsync(runtime.Dotnet, [runtime.Probe, "spin-kernel"], [runtime.Root],
            maxProcesses: 4, maxCpuTime: TimeSpan.FromSeconds(1));
        // STATUS_QUOTA_EXCEEDED comes from the user+kernel watchdog, not the user-only job limit.
        Assert.Equal(unchecked((int)0xC0000044), exitCode);
        Assert.True(elapsed.Elapsed < TimeSpan.FromSeconds(15), $"CPU limit took {elapsed.Elapsed}.");
    }

    [WindowsFact]
    public async Task JobMemoryLimitStopsAllocation()
    {
        var (exitCode, output) = await RunAsync(runtime.Dotnet, [runtime.Probe, "allocate", "512"], [runtime.Root],
            maxProcesses: 4, maxMemoryBytes: 256L * 1024 * 1024);
        Assert.Equal(1, exitCode);
        Assert.Contains("OutOfMemoryException", output, StringComparison.Ordinal);
    }

    [WindowsFact]
    public async Task ChildProcessCreationIsDeniedByDefault()
    {
        Assert.Equal(1, (await ProbeAsync(runtime, null, "spawn", Command)).ExitCode);
    }

    [WindowsFact]
    public async Task DescendantsAreKilledWhenThePrimaryExits()
    {
        // LPAC tokens cannot create child processes from most images at all, so exercise the
        // Job Object with a standard AppContainer that is allowed to spawn.
        var options = Standard with { RestrictChildProcesses = false };
        await using var worker = await LaunchAsync(runtime.Dotnet, [runtime.Probe, "spawn-descendant", Command],
            [runtime.Root, Command], options: options, maxProcesses: 4);
        using var output = new StreamReader(worker.StandardOutput);
        var line = await output.ReadLineAsync();
        Assert.True(int.TryParse(line, NumberStyles.Integer, CultureInfo.InvariantCulture, out var descendantId), line);
        var rest = await output.ReadToEndAsync();
        Assert.True(await worker.WaitForExitAsync() == 0, rest);
        try
        {
            using var descendant = Process.GetProcessById(descendantId);
            Assert.True(descendant.WaitForExit(TimeSpan.FromSeconds(10)), "The descendant outlived the primary worker.");
        }
        catch (ArgumentException)
        {
            // Already gone.
        }
    }

    [WindowsFact]
    public async Task ProtectedLocationsUnreadableByLpacAreRejectedWithDeploymentGuidance()
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var exception = await Assert.ThrowsAsync<WorkerLaunchException>(
            async () => await LaunchAsync(Command, ["/d", "/c", "exit", "0"], [Command, profile]));
        Assert.Contains("protected location", exception.Message, StringComparison.Ordinal);
        Assert.Contains("Microsoft.NETCore.App", exception.Message, StringComparison.Ordinal);
    }
}
