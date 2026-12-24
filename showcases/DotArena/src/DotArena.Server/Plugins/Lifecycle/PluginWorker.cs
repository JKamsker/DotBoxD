using System.Diagnostics;
using System.Globalization;
using DotArena.Contracts.Ipc;
using DotArena.Server.Plugins.Hosting;
using DotBoxD.Capabilities;
using DotBoxD.Isolation;
using DotBoxD.Services.Transport;

namespace DotArena.Server.Plugins.Lifecycle;

/// <summary>
/// One running plugin worker process and its RPC channel. The channel is always the worker's own standard input and
/// output, opened only after the worker proves the per-launch secret the host put in its environment, so no other
/// process can connect in its place (there is no named pipe to find or race for).
/// An isolated worker runs in DotBoxD.Isolation's OS sandbox (a Less Privileged AppContainer in a Job Object on
/// Windows, bubblewrap in a cgroup on Linux): no network, only the runtime and its own directory, nowhere to write,
/// no child processes, memory and CPU rate capped by the OS. A plain worker is an ordinary child process whose memory the supervisor
/// samples instead.
/// </summary>
internal sealed class PluginWorker : IAsyncDisposable
{
    // The sandbox's lifetime and total CPU caps are for short jobs; a plugin lives as long as the game.
    private static readonly TimeSpan WorkerLifetime = TimeSpan.FromDays(24);

    private readonly WorkerProcess _process;
    private readonly CancellationTokenSource _revocation;
    private volatile string? _quarantineReason;

    private PluginWorker(WorkerProcess process, CancellationTokenSource revocation, bool isolated)
    {
        _process = process;
        _revocation = revocation;
        IsIsolated = isolated;
        Exited = process.WaitForExitAsync().AsTask();
    }

    public int Id => _process.ProcessId;

    public bool IsIsolated { get; }

    /// <summary>Completes with the exit code when the worker process ends.</summary>
    public Task<int> Exited { get; }

    /// <summary>The worker's memory as the OS reports it (the sandbox's resident total, or private bytes).</summary>
    public long? MemoryBytes => _process.GetUsage()?.ResidentBytes;

    /// <summary>Starts an isolated worker and returns it with its authenticated RPC channel.</summary>
    public static async Task<(PluginWorker Worker, IRpcChannel Channel)> LaunchIsolatedAsync(
        WorkerSupervisor supervisor, string name, string dllPath, ArenaLimits limits, Action<string> output)
    {
        var runtime = WorkerRuntime.Current;
        var (session, revocation) = Session(name);
        try
        {
            var profile = new IsolationProfile(
                "dotarena-" + name,
                AllowedReadPaths: [.. runtime.ReadPaths, Path.GetDirectoryName(dllPath)!],
                MaxMemoryBytes: limits.WorkerMemoryBytes,
                MaxProcesses: OperatingSystem.IsLinux() ? limits.WorkerMaxTasks : limits.WorkerMaxProcesses,
                MaxLifetime: WorkerLifetime)
            {
                MaxCpuTime = WorkerLifetime,
                MaxCpus = limits.WorkerMaxCpus,
                MaxScratchBytes = limits.WorkerScratchBytes
            };
            var request = new WorkerLaunchRequest(
                session.Identity,
                runtime.Host,
                [dllPath, PluginWorkerConnection.StdioArgument],
                Environment(limits))
            {
                Session = session,
                Authenticator = WorkerIpcAuthenticator.CreateRandom()
            };
            var process = await supervisor.StartAsync(request, profile).ConfigureAwait(false);
            return Open(process, session, revocation, isolated: true, output);
        }
        catch
        {
            revocation.Dispose();
            throw;
        }
    }

    /// <summary>Starts a plain worker process and returns it with its authenticated RPC channel.</summary>
    public static async Task<(PluginWorker Worker, IRpcChannel Channel)> LaunchPlainAsync(
        string name, string dllPath, ArenaLimits limits, Action<string> output)
    {
        var (session, revocation) = Session(name);
        var authenticator = WorkerIpcAuthenticator.CreateRandom();
        var startInfo = new ProcessStartInfo("dotnet")
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        startInfo.ArgumentList.Add(dllPath);
        startInfo.ArgumentList.Add(PluginWorkerConnection.StdioArgument);
        foreach (var (key, value) in Environment(limits))
        {
            startInfo.Environment[key] = value;
        }

        startInfo.Environment["DOTBOXD_WORKER_AUTH"] = authenticator.ExportToken();
        WorkerProcess? process = null;
        try
        {
            process = new WorkerProcess(Process.Start(startInfo)!, WorkerLifetime, MeasurePlain);
            using var startup = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            await process.AuthenticateAsync(authenticator, session, cancellationToken: startup.Token).ConfigureAwait(false);
            return Open(process, session, revocation, isolated: false, output);
        }
        catch
        {
            if (process is not null)
            {
                await process.DisposeAsync().ConfigureAwait(false);
            }

            revocation.Dispose();
            throw;
        }
    }

    /// <summary>Why the worker stopped itself from being served (for example an output flood), or <see langword="null"/>.</summary>
    public string? QuarantineReason => _quarantineReason;

    public void Kill() => _process.KillTree();

    private void Quarantine(string reason)
    {
        _quarantineReason = reason;
        Kill();
    }

    public async ValueTask DisposeAsync()
    {
        Kill();
        await _revocation.CancelAsync().ConfigureAwait(false);
        await _process.DisposeAsync().ConfigureAwait(false);
        _revocation.Dispose();
    }

    private static (PluginWorker, IRpcChannel) Open(
        WorkerProcess process, CapabilitySession session, CancellationTokenSource revocation, bool isolated, Action<string> output)
    {
        var channel = process.OpenRpcChannel(session, PluginWorkerConnection.MaxFrameBytes, PluginWorkerConnection.MaxFramesPerSecond);
        var worker = new PluginWorker(process, revocation, isolated);
        var pacer = OutputPacer.ForWorker();
        _ = PluginLauncher.PumpAsync(new StreamReader(process.StandardError), output, pacer, () => worker.Quarantine(pacer.Describe()));
        if (!isolated)
        {
            TryLowerPriority(process.ProcessId);
        }

        return (worker, channel);
    }

    private static (CapabilitySession Session, CancellationTokenSource Revocation) Session(string name)
    {
        var revocation = new CancellationTokenSource();
        return (new CapabilitySession(new PluginIdentity(name, "1"), 1, revocation.Token), revocation);
    }

    // The runtime runs inside the memory cap with headroom, so it fails an allocation (an exception the worker sees)
    // before the OS limit kills it. DOTNET_GC* and DOTNET_Thread_DefaultStackSize values are hexadecimal.
    private static Dictionary<string, string> Environment(ArenaLimits limits)
    {
        var environment = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["DOTNET_EnableDiagnostics"] = "0",
            ["DOTNET_GCHeapHardLimit"] = (limits.WorkerMemoryBytes * 3 / 4).ToString("X", CultureInfo.InvariantCulture),
            ["DOTNET_PROCESSOR_COUNT"] = "2",
            ["DOTNET_SYSTEM_GLOBALIZATION_INVARIANT"] = "1"
        };
        if (!OperatingSystem.IsLinux())
        {
            return environment;
        }

        // On Linux the cap is also an address-space limit, and a .NET process reserves far more address space than
        // it uses: left alone, the GC reserves about half the limit whatever its hard limit says, every thread
        // reserves an 8 MiB stack, and glibc reserves 64 MiB per malloc arena (eight arenas per core by default).
        // That left a worker under 100 MiB to grow into, and it died with "Out of memory" once it started a few more
        // threads. So the heap gets an eighth of the cap inside a reservation of a quarter, stacks are 1 MiB, and
        // glibc gets two arenas.
        environment["DOTNET_GCHeapHardLimit"] = (limits.WorkerMemoryBytes / 8).ToString("X", CultureInfo.InvariantCulture);
        environment["DOTNET_GCRegionRange"] = (limits.WorkerMemoryBytes / 4).ToString("X", CultureInfo.InvariantCulture);
        environment["DOTNET_Thread_DefaultStackSize"] = "100000";
        environment["MALLOC_ARENA_MAX"] = "2";
        return environment;
    }

    private static WorkerResourceUsage? MeasurePlain(Process process)
    {
        try
        {
            process.Refresh();
            return process.HasExited ? null : new WorkerResourceUsage(process.TotalProcessorTime, process.PrivateMemorySize64, 1);
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    // A plain worker is trusted; this only keeps a busy one from crowding the game loop. An isolated worker cannot be
    // asked nicely: the sandbox caps its CPU rate (and on Windows fixes its priority class) from outside.
    private static void TryLowerPriority(int processId)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            process.PriorityClass = ProcessPriorityClass.BelowNormal;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception
            or PlatformNotSupportedException)
        {
            // Best effort: the process exited, or the OS refused.
        }
    }
}
