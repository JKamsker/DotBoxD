using System.IO.Pipes;
using System.Net;
using System.Net.Sockets;
using System.Runtime.Versioning;
using DotBoxD.Capabilities;
using DotBoxD.Isolation;
using static DotBoxD.Kernels.Tests.Isolation.WindowsWorkers;

namespace DotBoxD.Kernels.Tests.Isolation;

[Collection(WindowsIsolationCollection.Name)]
[SupportedOSPlatform("windows10.0.16299")]
public sealed class WindowsWorkerIsolationTests
{
    [WindowsFact]
    public async Task WindowsWorkerDoesNotInheritHostEnvironmentSecrets()
    {
        var marker = "DOTBOXD_TEST_" + Guid.NewGuid().ToString("N");
        Environment.SetEnvironmentVariable(marker, "host-only");
        try
        {
            var (exitCode, output) = await RunAsync(Command, ["/d", "/c", "set"], [Command]);
            Assert.Equal(0, exitCode);
            Assert.DoesNotContain(marker + "=", output, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            Environment.SetEnvironmentVariable(marker, null);
        }
    }

    [WindowsFact]
    public async Task WindowsWorkerCannotReadAnUnlistedFile()
    {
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

    [WindowsFact]
    public async Task WindowsWorkersReadOnlyTheirOwnData()
    {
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
            await using var workerA = await LaunchAsync(Command, ["/d", "/q"], [Command, first.FullName]);
            await using var workerB = await LaunchAsync(Command, ["/d", "/q"], [Command, second.FullName]);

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

    [WindowsFact]
    public async Task SharedReadLeasesAreRemovedIndividuallyEvenWhenWorkersStopOutOfOrder()
    {
        var root = Directory.CreateTempSubdirectory("dotboxd-shared-");
        try
        {
            var file = Path.Combine(root.FullName, "data.txt");
            await File.WriteAllTextAsync(file, "shared");
            var before = AccessRules(root);
            var child = new FileInfo(file);
            var childBefore = AccessRules(child);
            await using var first = await LaunchAsync(Command, ["/d", "/q"], [Command, root.FullName]);
            await using var second = await LaunchAsync(Command, ["/d", "/q"], [Command, root.FullName]);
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

    [WindowsFact]
    public async Task SingleProcessWorkerCannotStartAChildAndUsageTracksTheJob()
    {
        var (exitCode, output) = await RunAsync(Command, ["/d", "/c", Command, "/d", "/c", "echo", "child-started"], [Command],
            options: new WindowsAppContainerOptions { RestrictChildProcesses = false });
        Assert.NotEqual(0, exitCode);
        Assert.DoesNotContain("child-started", output, StringComparison.Ordinal);

        await using var live = await LaunchAsync(Command, ["/d", "/q"], [Command]);
        Assert.Equal(1, live.GetUsage()?.ProcessCount);
        live.KillTree();
        await live.WaitForExitAsync();
        Assert.Null(live.GetUsage());
    }

    [WindowsFact]
    public async Task WorkerRunsBelowNormalPriorityUnderItsCpuRateCap()
    {
        await using var live = await LaunchAsync(Command, ["/d", "/q"], [Command], maxCpus: 0.5);
        using var process = System.Diagnostics.Process.GetProcessById(live.ProcessId);

        // The Job Object fixes the class for every process in it, so the worker cannot raise it either.
        Assert.Equal(System.Diagnostics.ProcessPriorityClass.BelowNormal, process.PriorityClass);
        live.KillTree();
        await live.WaitForExitAsync();
    }

    [WindowsFact]
    public async Task CancellationTerminatesAWorkerThatNeverRespondsToTheHandshake()
    {
        await using var worker = await LaunchAsync(Command, ["/d", "/c", "for", "/L", "%i", "in", "(1,0,2)", "do", "@rem"], [Command]);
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

    [WindowsFact]
    public Task WindowsWorkerCannotReachAHostIPv4LoopbackListener()
        => AssertLoopbackUnreachableAsync(IPAddress.Loopback, "127.0.0.1");

    [WindowsFact]
    public Task WindowsWorkerCannotReachAHostIPv6LoopbackListener()
        => AssertLoopbackUnreachableAsync(IPAddress.IPv6Loopback, "[::1]");

    [WindowsFact]
    public async Task WindowsWorkerCannotOpenAHostNamedPipeEndpoint()
    {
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

    internal static string Curl
    {
        get
        {
            // curl.exe ships with Windows 10 1803 and newer; a missing binary must fail, not pass.
            var curl = Path.Combine(Environment.SystemDirectory, "curl.exe");
            Assert.True(File.Exists(curl), $"The network isolation tests require {curl}.");
            return curl;
        }
    }

    private static async Task AssertLoopbackUnreachableAsync(IPAddress address, string host)
    {
        using var listener = new TcpListener(address, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        string[] arguments = ["--connect-timeout", "1", "--max-time", "2", $"http://{host}:{port}/"];
        // A standard AppContainer proves curl itself runs and only the connection is refused.
        var (standardExit, _) = await RunAsync(Curl, arguments, [Curl],
            options: new WindowsAppContainerOptions { UseLessPrivilegedAppContainer = false });
        Assert.True(standardExit is 7 or 28, $"Unexpected curl exit code {standardExit}.");
        // Under LPAC Winsock cannot even initialize (exit 2) or the connection is refused.
        var (exitCode, _) = await RunAsync(Curl, arguments, [Curl]);
        Assert.True(exitCode is 2 or 7 or 28, $"Unexpected curl exit code {exitCode}.");
        Assert.False(listener.Pending());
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

    internal static async Task AssertReadDeniedAsync(string path, WindowsAppContainerOptions? options = null)
    {
        var (exitCode, output) = await RunAsync(Command, ["/d", "/c", "type", path], [Command], options: options);
        Assert.Equal(1, exitCode);
        Assert.Empty(output);
    }
}
