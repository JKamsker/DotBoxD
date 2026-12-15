using System.IO.Pipes;
using System.Net;
using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using DotBoxD.Capabilities;
using DotBoxD.Isolation;

namespace DotBoxD.Kernels.Tests.Isolation;

[SupportedOSPlatform("windows10.0.16299")]
public sealed class WindowsWorkerIsolationTests
{
    private static readonly string Command = Path.Combine(Environment.SystemDirectory, "cmd.exe");
    private static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(15);

    [Fact]
    public async Task WindowsWorkerDoesNotInheritHostEnvironmentSecrets()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 16299))
            return;

        var marker = "DOTBOXD_TEST_" + Guid.NewGuid().ToString("N");
        Environment.SetEnvironmentVariable(marker, "host-only");
        try
        {
            await using var worker = await LaunchAsync(Command, ["/d", "/c", "set"]);
            using var output = new StreamReader(worker.StandardOutput);
            var outputTask = output.ReadToEndAsync();
            Assert.Equal(0, await worker.WaitForExitAsync());
            Assert.DoesNotContain(marker + "=", await outputTask, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            Environment.SetEnvironmentVariable(marker, null);
        }
    }

    [Fact]
    public async Task WindowsWorkerCannotReadAnUnlistedFile()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 16299))
            return;

        var protectedFile = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(protectedFile, "host-only-data");
            await AssertReadDeniedAsync(protectedFile);
        }
        finally
        {
            File.Delete(protectedFile);
        }
    }

    [Fact]
    public async Task WindowsWorkersReadOnlyTheirOwnData()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 16299))
            return;

        var root = Directory.CreateTempSubdirectory("dotboxd-test-");
        try
        {
            var first = root.CreateSubdirectory("first worker");
            var second = root.CreateSubdirectory("second worker");
            var firstFile = Path.Combine(first.FullName, "data.txt");
            var secondFile = Path.Combine(second.FullName, "data.txt");
            const string firstContent = "alpha-sentinel";
            const string secondContent = "beta-sentinel";
            await File.WriteAllTextAsync(firstFile, firstContent);
            await File.WriteAllTextAsync(secondFile, secondContent);
            var before = AccessRules(root);
            var firstBefore = AccessRules(first);
            var secondBefore = AccessRules(second);
            await using var workerA = await LaunchAsync(Command, ["/d", "/q"], first.FullName);
            await using var workerB = await LaunchAsync(Command, ["/d", "/q"], second.FullName);

            Assert.Equal(before, AccessRules(root));
            await CheckReadsAsync(workerA, firstFile, secondFile, firstContent, secondContent);
            await CheckReadsAsync(workerB, secondFile, firstFile, secondContent, firstContent);
            Assert.Equal(firstBefore, AccessRules(first));
            Assert.Equal(secondBefore, AccessRules(second));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    private static async Task CheckReadsAsync(WorkerProcess worker, string own, string other, string expected, string denied)
    {
        using var input = new StreamWriter(worker.StandardInput) { AutoFlush = true };
        using var output = new StreamReader(worker.StandardOutput);
        await input.WriteLineAsync($"type \"{own}\" || exit /b 2");
        await input.WriteLineAsync($"type \"{other}\" && exit /b 3");
        await input.WriteLineAsync("exit /b 0");
        var result = output.ReadToEndAsync();
        Assert.Equal(0, await worker.WaitForExitAsync());
        var text = await result;
        Assert.Contains(expected, text, StringComparison.Ordinal);
        Assert.DoesNotContain(denied, text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SharedReadLeasesAreRemovedIndividuallyEvenWhenWorkersStopOutOfOrder()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 16299))
            return;

        var root = Directory.CreateTempSubdirectory("dotboxd-shared-");
        try
        {
            var file = Path.Combine(root.FullName, "data.txt");
            await File.WriteAllTextAsync(file, "shared");
            var before = AccessRules(root);
            var child = new FileInfo(file);
            var childBefore = AccessRules(child);
            await using var first = await LaunchAsync(Command, ["/d", "/q"], root.FullName);
            await using var second = await LaunchAsync(Command, ["/d", "/q"], root.FullName);
            Assert.NotEqual(before, AccessRules(root));
            Assert.NotEqual(childBefore, AccessRules(child));
            first.KillTree();
            await first.WaitForExitAsync();
            Assert.NotEqual(before, AccessRules(root));
            Assert.NotEqual(childBefore, AccessRules(child));
            await CheckReadsAsync(second, file, Path.Combine(root.FullName, "absent.txt"), "shared", "unavailable");
            Assert.Equal(before, AccessRules(root));
            Assert.Equal(childBefore, AccessRules(child));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task SingleProcessWorkerCannotStartAChildAndUsageTracksTheJob()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 16299))
            return;

        await using var denied = await LaunchAsync(Command,
            ["/d", "/c", Command, "/d", "/c", "echo", "child-started"]);
        using var deniedOutput = new StreamReader(denied.StandardOutput);
        var deniedText = deniedOutput.ReadToEndAsync();
        Assert.NotEqual(0, await denied.WaitForExitAsync());
        Assert.Empty(await deniedText);

        await using var live = await LaunchAsync(Command, ["/d", "/q"]);
        Assert.Equal(1, live.GetUsage()?.ProcessCount);
        live.KillTree();
        await live.WaitForExitAsync();
        Assert.Null(live.GetUsage());
    }

    [Fact]
    public async Task CancellationTerminatesAWorkerThatNeverRespondsToTheHandshake()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 16299))
            return;

        await using var worker = await LaunchAsync(Command, ["/d", "/c", "for", "/L", "%i", "in", "(1,0,2)", "do", "@rem"]);
        var session = new CapabilitySession(new PluginIdentity("test", "1"), 1);
        using var cancel = new CancellationTokenSource();
        var proof = worker.AuthenticateAsync(WorkerIpcAuthenticator.CreateRandom(), session,
            cancellationToken: cancel.Token).AsTask();
        await Task.Delay(TimeSpan.FromMilliseconds(100));
        Assert.False(proof.IsCompleted);
        await cancel.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => proof.WaitAsync(TimeSpan.FromSeconds(5)));
        await worker.WaitForExitAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(worker.HasExited);
    }

    [Fact]
    public async Task WindowsWorkerCannotReachAHostLoopbackListener()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 16299))
            return;

        var curl = Path.Combine(Environment.SystemDirectory, "curl.exe");
        if (!File.Exists(curl))
            return;

        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        await using var worker = await LaunchAsync(
            curl, ["--connect-timeout", "1", "--max-time", "2", $"http://127.0.0.1:{port}/"]);

        var exitCode = await worker.WaitForExitAsync();
        Assert.False(listener.Pending());
        Assert.True(exitCode is 7 or 28, $"Unexpected curl exit code {exitCode}.");
    }

    [Fact]
    public async Task WindowsWorkerCannotOpenAHostNamedPipeEndpoint()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 16299))
            return;

        var pipeName = "dotboxd-privileged-" + Guid.NewGuid().ToString("N");
        await using var listener = new NamedPipeServerStream(
            pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        using var stop = new CancellationTokenSource(Lifetime);
        var connection = listener.WaitForConnectionAsync(stop.Token);
        var read = AssertReadDeniedAsync(@"\\.\pipe\" + pipeName);
        Assert.Same(read, await Task.WhenAny(read, connection));
        await read;
        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => connection);
    }

    private static async Task AssertReadDeniedAsync(string path)
    {
        await using var worker = await LaunchAsync(Command, ["/d", "/c", "type", path]);
        using var output = new StreamReader(worker.StandardOutput);
        Assert.Equal(1, await worker.WaitForExitAsync());
        Assert.Empty(await output.ReadToEndAsync());
    }

    private static string AccessRules(FileSystemInfo entry)
    {
        FileSystemSecurity security = entry is DirectoryInfo directory
            ? directory.GetAccessControl(AccessControlSections.Access)
            : ((FileInfo)entry).GetAccessControl(AccessControlSections.Access);
        var descriptor = new RawSecurityDescriptor(security.GetSecurityDescriptorBinaryForm(), 0);
        // Windows may mark the DACL as auto-inherited on its first write. Compare all
        // access entries (including their inheritance flags) and retain DACL protection.
        descriptor.SetFlags(descriptor.ControlFlags & ~ControlFlags.DiscretionaryAclAutoInherited);
        return descriptor.GetSddlForm(AccessControlSections.Access);
    }

    private static ValueTask<WorkerProcess> LaunchAsync(string executable, string[] arguments, string? root = null)
    {
        var profile = new IsolationProfile("windows-adversarial",
            AllowedReadPaths: root is null ? [executable] : [executable, root],
            MaxProcesses: 1, MaxLifetime: Lifetime)
        { RequireAuthenticatedIpc = false };
        return new WindowsAppContainerBackend().LaunchAsync(
            new WorkerLaunchRequest(new PluginIdentity(Guid.NewGuid().ToString("N"), "1"), executable, arguments),
            profile);
    }
}
