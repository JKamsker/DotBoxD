using System.IO.Pipes;
using DotBoxD.Capabilities;
using DotBoxD.Isolation;
using static DotBoxD.Kernels.Tests.Isolation.LinuxWorkerEnvironment;

namespace DotBoxD.Kernels.Tests.Isolation;

/// <summary>OS-enforced limits observed from uncooperative payloads.</summary>
public sealed class LinuxWorkerEnforcementTests
{
    private const long MiB = 1024 * 1024;

    [LinuxWorkerFact]
    public async Task EachWorkerRunsInItsOwnCgroupWithProfileLimits()
    {
        var profile = ShellProfile(TimeSpan.FromSeconds(10), maxProcesses: 24, maxMemoryBytes: 96 * MiB);
        await using var worker = await CreateBackend().LaunchAsync(Shell("echo ready; read -r line"), profile);
        using var output = new StreamReader(worker.StandardOutput);
        Assert.Equal("ready", await output.ReadLineAsync());

        var cgroup = CgroupOf(worker.ProcessId);
        Assert.Equal(Path.GetFullPath(CgroupParent!).TrimEnd('/'), Path.GetDirectoryName(cgroup));
        Assert.Equal((96 * MiB).ToString(System.Globalization.CultureInfo.InvariantCulture), Read(cgroup, "memory.max"));
        Assert.Equal("0", Read(cgroup, "memory.swap.max"));
        Assert.Equal("1", Read(cgroup, "memory.oom.group"));
        Assert.Equal("24", Read(cgroup, "pids.max"));
        await worker.DisposeAsync();
        Assert.False(Directory.Exists(cgroup));
    }

    [LinuxWorkerFact]
    public async Task ProfileCpuLimitBecomesTheCgroupQuota()
    {
        var profile = ShellProfile(TimeSpan.FromSeconds(10)) with { MaxCpus = 0.5 };
        await using var worker = await CreateBackend().LaunchAsync(Shell("echo ready; read -r line"), profile);
        using var output = new StreamReader(worker.StandardOutput);
        Assert.Equal("ready", await output.ReadLineAsync());

        Assert.Equal("50000 100000", Read(CgroupOf(worker.ProcessId), "cpu.max"));
    }

    [LinuxWorkerFact(RequiresCgroup = false)]
    public async Task ProfileCpuLimitIsRefusedWithoutACgroupToEnforceIt()
    {
        var backend = new LinuxBubblewrapBackend(new LinuxBubblewrapOptions { AllowPerProcessLimitsOnly = true });
        var profile = ShellProfile(TimeSpan.FromSeconds(5)) with { MaxCpus = 1 };

        await Assert.ThrowsAsync<WorkerIsolationUnavailableException>(() => backend.LaunchAsync(Shell("exit 0"), profile).AsTask());
    }

    [LinuxWorkerFact]
    public async Task SharedMemoryExhaustionIsKilledByTheCgroupMemoryLimit()
    {
        // tmpfs pages are not address space, so only the cgroup can bound them.
        const string script = """
            s=x; i=0
            while [ $i -lt 20 ]; do s=$s$s; i=$((i + 1)); done
            n=0
            while :; do printf '%s' "$s" >> /dev/shm/fill || exit 9; n=$((n + 1)); echo "written=$n"; done
            """;
        var profile = ShellProfile(TimeSpan.FromSeconds(30), maxMemoryBytes: 64 * MiB);
        await using var worker = await CreateBackend().LaunchAsync(Shell(script), profile);
        var (exitCode, output) = await RunAsync(worker);

        Assert.Equal(137, exitCode);
        Assert.InRange(LastWritten(output), 1, 64);
    }

    [LinuxWorkerFact]
    public async Task MemfdExhaustionIsKilledByTheCgroupMemoryLimit()
    {
        var (request, profile) = DotnetWorker(["memfd"], 512 * MiB);
        await using var worker = await CreateBackend().LaunchAsync(request, profile);
        var (exitCode, output) = await RunAsync(worker);

        Assert.True(exitCode == 137, $"Worker exited with {exitCode}: {output}");
        Assert.InRange(LastWritten(output), 1, 512);
    }

    [LinuxWorkerFact]
    public async Task ProcessLimitCoversTheWholeSandboxNotOnlyThePayload()
    {
        // Bubblewrap's monitor and namespace init need three tasks before the payload's rlimits apply.
        // A pids.max of two therefore stops the sandbox before the payload can run.
        var profile = ShellProfile(TimeSpan.FromSeconds(5), maxProcesses: 2);
        try
        {
            await using var worker = await CreateBackend().LaunchAsync(Shell("echo started; exit 0"), profile);
            var (exitCode, output) = await RunAsync(worker);
            Assert.NotEqual(0, exitCode);
            Assert.DoesNotContain("started", output, StringComparison.Ordinal);
        }
        catch (WorkerIsolationUnavailableException)
        {
            // Bubblewrap could not even create the namespace child.
        }

        // With one task bubblewrap cannot create the namespace child at all. That is a launch
        // failure, never an already-exited worker returned as if it had started.
        await Assert.ThrowsAsync<WorkerIsolationUnavailableException>(() => CreateBackend()
            .LaunchAsync(Shell("exit 0"), ShellProfile(TimeSpan.FromSeconds(5), maxProcesses: 1)).AsTask());

        await using var allowed = await CreateBackend().LaunchAsync(Shell("echo started"), ShellProfile(TimeSpan.FromSeconds(5), maxProcesses: 4));
        Assert.Equal((0, "started\n"), await RunAsync(allowed));
    }

    [LinuxWorkerFact]
    public async Task PayloadSeesOnlyStandardDescriptorsWhileTheHostHoldsInheritableOnes()
    {
        using var pipe = new AnonymousPipeServerStream(PipeDirection.Out, HandleInheritability.Inheritable);
        var file = Path.GetTempFileName();
        try
        {
            await using var inheritable = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Inheritable);
            // The glob holds one directory descriptor while it expands, so four entries mean 0-2 only.
            const string script = "set -- /proc/self/fd/*; echo \"$#\"; echo \"$*\"";
            await using var worker = await CreateBackend().LaunchAsync(Shell(script), ShellProfile(TimeSpan.FromSeconds(5)));
            var (exitCode, output) = await RunAsync(worker);

            Assert.Equal(0, exitCode);
            Assert.True(output.StartsWith("4\n", StringComparison.Ordinal), output);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [LinuxWorkerFact]
    public async Task SyscallFilterDeniesNamespacesMountsTracingAndUnscopedSockets()
    {
        var (request, profile) = DotnetWorker(["syscalls"], 512 * MiB);
        await using var worker = await CreateBackend().LaunchAsync(request, profile);
        var (exitCode, output) = await RunAsync(worker);

        Assert.True(exitCode == 0, $"Worker exited with {exitCode}: {output}");
        Assert.Contains("unshare=errno1", output, StringComparison.Ordinal);
        Assert.Contains("ptrace=errno1", output, StringComparison.Ordinal);
        Assert.Contains("mount=errno1", output, StringComparison.Ordinal);
        Assert.Contains("personality=errno1", output, StringComparison.Ordinal);
        // File watchers are charged to the host account's per-user quota, not to the worker's cgroup.
        Assert.Contains("inotify=errno1", output, StringComparison.Ordinal);
        Assert.Contains("socket-vsock=errno97", output, StringComparison.Ordinal);
        Assert.Contains("socket-netlink=errno97", output, StringComparison.Ordinal);
        Assert.Contains("socket-packet=errno97", output, StringComparison.Ordinal);
        Assert.Contains("socket-unix=allowed", output, StringComparison.Ordinal);
        Assert.Contains("socket-inet=allowed", output, StringComparison.Ordinal);
    }

    [LinuxWorkerFact]
    public async Task NetworkNamespaceBlocksExternalAddressesAndHostAbstractSockets()
    {
        using var host = new System.Net.Sockets.Socket(
            System.Net.Sockets.AddressFamily.Unix, System.Net.Sockets.SocketType.Stream, System.Net.Sockets.ProtocolType.Unspecified);
        var name = "dotboxd-test-" + Guid.NewGuid().ToString("N");
        host.Bind(new System.Net.Sockets.UnixDomainSocketEndPoint("\0" + name));
        host.Listen(1);
        // The address-space rlimit equals MaxMemoryBytes; leave the runtime room on many-core hosts.
        var (request, profile) = DotnetWorker(["network", name], 2048L * MiB);
        await using var worker = await CreateBackend().LaunchAsync(request, profile);
        var (exitCode, output) = await RunAsync(worker);

        Assert.True(exitCode == 0, $"Worker exited with {exitCode}: {output}");
        Assert.Contains("external=NetworkUnreachable", output, StringComparison.Ordinal);
        Assert.Contains("abstract=ConnectionRefused", output, StringComparison.Ordinal);
    }

    [LinuxWorkerFact]
    public async Task ScratchCapSizesTheWorkersTmpfs()
    {
        // Appends 4 KiB until the tmpfs is full and counts them. Builtins only: the per-user task rlimit can make
        // fork fail on a busy host. No cap keeps the 16 MiB default; a cap is rounded down to whole pages, never up.
        const string script = """
            s=x; i=0
            while [ $i -lt 12 ]; do s=$s$s; i=$((i + 1)); done
            n=0
            while printf '%s' "$s" >> /tmp/fill 2>/dev/null; do n=$((n + 1)); done
            echo "chunks=$n"
            """;
        var page = Environment.SystemPageSize;
        var backend = CreateBackend();
        Assert.Contains("chunks=4096\n", await RunScratchShellAsync(backend, script, null), StringComparison.Ordinal);
        Assert.Contains(
            "chunks=" + (16 * page / 4096).ToString(System.Globalization.CultureInfo.InvariantCulture) + "\n",
            await RunScratchShellAsync(backend, script, (16 * page) + 100),
            StringComparison.Ordinal);
    }

    [LinuxWorkerFact(RequiresCgroup = false)]
    public async Task ZeroScratchCapLeavesTheWorkerAReadOnlyTmp()
    {
        // Shell builtins only: without a cgroup the task limit counts every task of the host user, so nothing forks.
        var backend = new LinuxBubblewrapBackend(new LinuxBubblewrapOptions { AllowPerProcessLimitsOnly = true });
        var output = await RunScratchShellAsync(backend, "if echo x > /tmp/probe; then echo wrote; else echo denied; fi", 0);

        Assert.Contains("denied", output, StringComparison.Ordinal);
        Assert.DoesNotContain("wrote", output, StringComparison.Ordinal);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => RunScratchShellAsync(backend, "exit 0", -1));
    }

    [LinuxWorkerFact]
    public async Task DotnetWorkerStartsWithAReadOnlyTmp()
    {
        var (request, profile) = DotnetWorker(["syscalls"], 512 * MiB);
        await using var worker = await CreateBackend().LaunchAsync(request, profile with { MaxScratchBytes = 0 });
        var (exitCode, output) = await RunAsync(worker);

        Assert.True(exitCode == 0, $"Worker exited with {exitCode}: {output}");
    }

    private static async Task<string> RunScratchShellAsync(LinuxBubblewrapBackend backend, string script, long? maxScratchBytes)
    {
        var profile = ShellProfile(TimeSpan.FromSeconds(10)) with { MaxScratchBytes = maxScratchBytes };
        await using var worker = await backend.LaunchAsync(Shell(script), profile);
        return (await RunAsync(worker)).Output;
    }

    private static string Read(string cgroup, string file) => File.ReadAllText(Path.Combine(cgroup, file)).Trim();

    private static int LastWritten(string output) => output
        .Split('\n')
        .Where(line => line.StartsWith("written=", StringComparison.Ordinal))
        .Select(line => int.Parse(line.AsSpan(8), System.Globalization.CultureInfo.InvariantCulture))
        .DefaultIfEmpty(0)
        .Last();

    private static (WorkerLaunchRequest Request, IsolationProfile Profile) DotnetWorker(string[] arguments, long maxMemoryBytes)
    {
        var host = FindDotnetHost();
        var root = Path.GetDirectoryName(host)!;
        var output = AppContext.BaseDirectory.TrimEnd('/');
        var profile = new IsolationProfile("dotnet-worker",
            AllowedReadPaths: [host, Path.Combine(root, "host"), Path.Combine(root, "shared", "Microsoft.NETCore.App"), output],
            MaxMemoryBytes: maxMemoryBytes, MaxProcesses: 64, MaxLifetime: TimeSpan.FromSeconds(60))
        {
            RequireAuthenticatedIpc = false
        };
        var request = new WorkerLaunchRequest(new PluginIdentity("dotnet-worker", "1"), host,
            [Path.Combine(output, "DotBoxD.Isolation.TestWorker.dll"), .. arguments],
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["DOTNET_EnableDiagnostics"] = "0",
                // Hex, like every DOTNET_GC* value (32 MiB). Fixed CPU and malloc arena counts keep the
                // runtime's address-space reservations independent of the host's core count.
                ["DOTNET_GCHeapHardLimit"] = "2000000",
                ["DOTNET_PROCESSOR_COUNT"] = "2",
                ["MALLOC_ARENA_MAX"] = "2",
                ["DOTNET_SYSTEM_GLOBALIZATION_INVARIANT"] = "1",
            });
        return (request, profile);
    }

    private static string FindDotnetHost()
    {
        var candidates = new List<string>();
        if (Environment.ProcessPath is { } process && Path.GetFileName(process) == "dotnet")
            candidates.Add(process);
        candidates.AddRange((Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(directory => Path.Combine(directory, "dotnet")));
        var host = candidates.First(File.Exists);
        return File.ResolveLinkTarget(host, returnFinalTarget: true)?.FullName ?? host;
    }
}
