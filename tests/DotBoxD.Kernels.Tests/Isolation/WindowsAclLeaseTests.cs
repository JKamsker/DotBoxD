using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using DotBoxD.Capabilities;
using DotBoxD.Isolation;
using static DotBoxD.Kernels.Tests.Isolation.WindowsWorkers;

namespace DotBoxD.Kernels.Tests.Isolation;

/// <summary>ACL lease validation, release scrubbing and request validation.</summary>
[Collection(WindowsIsolationCollection.Name)]
[SupportedOSPlatform("windows10.0.16299")]
public sealed class WindowsAclLeaseTests(WindowsPrivateRuntime runtime)
{
    [WindowsFact]
    public async Task GrantedTreesContainingAJunctionAreRejectedAndLeftUnchanged()
    {
        var root = Directory.CreateTempSubdirectory("dotboxd-junction-");
        var target = Directory.CreateTempSubdirectory("dotboxd-junction-target-");
        try
        {
            var granted = root.CreateSubdirectory("granted");
            await File.WriteAllTextAsync(Path.Combine(target.FullName, "secret.txt"), "outside");
            var link = Path.Combine(granted.FullName, "link");
            CreateJunction(link, target.FullName);
            var grantedBefore = AccessRules(granted);
            var targetBefore = AccessRules(target);

            var tree = await Assert.ThrowsAsync<WorkerLaunchException>(
                async () => await LaunchAsync(Command, ["/d", "/c", "exit", "0"], [Command, granted.FullName]));
            Assert.Contains("reparse point", tree.Message, StringComparison.Ordinal);
            var through = await Assert.ThrowsAsync<WorkerLaunchException>(
                async () => await LaunchAsync(Command, ["/d", "/c", "exit", "0"], [Command, Path.Combine(link, "secret.txt")]));
            Assert.Contains("reparse point", through.Message, StringComparison.Ordinal);
            Assert.Equal(grantedBefore, AccessRules(granted));
            Assert.Equal(targetBefore, AccessRules(target));
        }
        finally
        {
            Directory.Delete(Path.Combine(root.FullName, "granted", "link"));
            root.Delete(recursive: true);
            target.Delete(recursive: true);
        }
    }

    [WindowsFact]
    public async Task ShortNamesAndDriveRootsCannotAliasAroundProtectedPaths()
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        foreach (var path in new[] { profile, ShortPath(profile) })
        {
            var read = await Assert.ThrowsAsync<WorkerLaunchException>(
                async () => await LaunchAsync(Command, ["/d", "/c", "exit", "0"], [Command, path]));
            Assert.Contains("protected location", read.Message, StringComparison.Ordinal);
        }

        foreach (var path in new[] { programFiles, ShortPath(programFiles), Path.GetPathRoot(Environment.SystemDirectory)! })
        {
            var write = await Assert.ThrowsAsync<WorkerLaunchException>(
                async () => await LaunchAsync(Command, ["/d", "/c", "exit", "0"], [Command], writePaths: [path]));
            Assert.Contains("protected location", write.Message, StringComparison.Ordinal);
        }
    }

    [WindowsFact]
    public async Task WorkerCreatedAppContainerEntriesAreRemovedOnReleaseButBaselineEntriesStay()
    {
        var root = Directory.CreateTempSubdirectory("dotboxd-scrub-");
        try
        {
            var writable = root.CreateSubdirectory("private");
            var baseline = new FileInfo(Path.Combine(writable.FullName, "baseline.txt"));
            await File.WriteAllTextAsync(baseline.FullName, "baseline");
            var security = baseline.GetAccessControl();
            security.AddAccessRule(new FileSystemAccessRule(
                new SecurityIdentifier("S-1-15-2-2"), FileSystemRights.Read, AccessControlType.Allow));
            baseline.SetAccessControl(security);
            var baselineBefore = AccessRules(baseline);
            var writableBefore = AccessRules(writable);
            var shared = Path.Combine(writable.FullName, "shared.bin");

            var (exitCode, _) = await RunAsync(runtime.Dotnet, [runtime.Probe, "share", shared, "S-1-15-2-1"],
                [runtime.Root], writePaths: [writable.FullName], maxProcesses: 4);

            Assert.Equal(0, exitCode);
            Assert.True(File.Exists(shared));
            Assert.DoesNotContain(ExplicitSids(new FileInfo(shared)),
                sid => sid.StartsWith("S-1-15-2-", StringComparison.Ordinal) || sid.StartsWith("S-1-15-3-", StringComparison.Ordinal));
            Assert.Equal(baselineBefore, AccessRules(baseline));
            Assert.Equal(writableBefore, AccessRules(writable));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [WindowsFact]
    public async Task OrphanCleanupUndoesTheGrantsOfACrashedHost()
    {
        var root = Directory.CreateTempSubdirectory("dotboxd-orphan-");
        try
        {
            var state = Path.Combine(root.FullName, "state");
            var writable = root.CreateSubdirectory("private");
            var before = AccessRules(writable);
            using (var host = Process.Start(new ProcessStartInfo(runtime.Dotnet)
            {
                ArgumentList = { WindowsPrivateRuntime.HostProbe, "crash-host", state, writable.FullName },
                RedirectStandardOutput = true,
                UseShellExecute = false
            })!)
            {
                Assert.Equal("launched", (await host.StandardOutput.ReadLineAsync())?.Trim());
                await host.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(20));
            }

            Assert.Single(Directory.GetFiles(state, "*.lease"));
            Assert.NotEqual(before, AccessRules(writable));

            var result = new WindowsAppContainerBackend(new WindowsAppContainerOptions { StateDirectory = state })
                .RemoveOrphanedResources();

            Assert.Empty(result.Errors);
            Assert.Equal(1, result.RemovedLeases);
            Assert.Empty(Directory.GetFiles(state, "*.lease"));
            Assert.Equal(before, AccessRules(writable));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [WindowsFact]
    public void OrphanCleanupDeletesProfilesWhoseOwnerIsGone()
    {
        var name = "DotBoxD.7ffffff1.1." + Guid.NewGuid().ToString("N")[..16];
        Assert.Equal(0, CreateAppContainerProfile(name, "test", "test", IntPtr.Zero, 0, out var sid));
        FreeSid(sid);
        Assert.Contains(name, RegisteredProfiles(), StringComparer.OrdinalIgnoreCase);

        var result = new WindowsAppContainerBackend().RemoveOrphanedResources();

        Assert.DoesNotContain(name, RegisteredProfiles(), StringComparer.OrdinalIgnoreCase);
        Assert.True(result.RemovedProfiles >= 1);
    }

    [WindowsFact]
    public async Task InvalidRequestsFailClosed()
    {
        var backend = new WindowsAppContainerBackend();
        var networked = new IsolationProfile("networked", RequireNetworkIsolation: false, AllowedReadPaths: [Command]);
        Assert.False(backend.IsSupported(networked));
        await Assert.ThrowsAsync<WorkerIsolationUnavailableException>(async () => await backend.LaunchAsync(
            new WorkerLaunchRequest(new PluginIdentity("p", "1"), Command), networked));
        await Assert.ThrowsAsync<WorkerIsolationUnavailableException>(async () => await new WorkerSupervisor(backend)
            .StartAsync(new WorkerLaunchRequest(new PluginIdentity("p", "1"), Command), networked));

        await Assert.ThrowsAsync<WorkerLaunchException>(
            async () => await LaunchAsync(Command, ["/c", "echo a\0b"], [Command]));
        var profile = new IsolationProfile("p", AllowedReadPaths: [Command]) { RequireAuthenticatedIpc = false };
        var nullValue = new Dictionary<string, string> { ["DOTBOXD_NULL"] = null! };
        await Assert.ThrowsAsync<WorkerLaunchException>(async () => await backend.LaunchAsync(
            new WorkerLaunchRequest(new PluginIdentity("p", "1"), Command, ["/c", "exit"], nullValue), profile));
    }

    private static IEnumerable<string> ExplicitSids(FileInfo file)
        => file.GetAccessControl().GetAccessRules(true, false, typeof(SecurityIdentifier))
            .Cast<FileSystemAccessRule>()
            .Select(rule => rule.IdentityReference.Value);

    private static void CreateJunction(string link, string target)
    {
        using var mklink = Process.Start(new ProcessStartInfo(Command)
        {
            ArgumentList = { "/d", "/c", "mklink", "/J", link, target },
            RedirectStandardOutput = true,
            UseShellExecute = false
        })!;
        mklink.StandardOutput.ReadToEnd();
        mklink.WaitForExit();
        Assert.Equal(0, mklink.ExitCode);
    }

    private static string ShortPath(string path)
    {
        var buffer = new StringBuilder(1024);
        return GetShortPathNameW(path, buffer, buffer.Capacity) is > 0 and < 1024 ? buffer.ToString() : path;
    }

    private static List<string> RegisteredProfiles()
    {
        using var mappings = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
            @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppContainer\Mappings");
        return mappings?.GetSubKeyNames()
            .Select(sid =>
            {
                using var mapping = mappings.OpenSubKey(sid);
                return mapping?.GetValue("Moniker") as string;
            })
            .OfType<string>()
            .ToList() ?? [];
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int GetShortPathNameW(string longPath, StringBuilder shortPath, int bufferLength);

    [DllImport("userenv.dll", CharSet = CharSet.Unicode)]
    private static extern int CreateAppContainerProfile(
        string name, string displayName, string description, IntPtr capabilities, uint capabilityCount, out IntPtr sid);

    [DllImport("advapi32.dll")]
    private static extern IntPtr FreeSid(IntPtr sid);
}
