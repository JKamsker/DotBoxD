using DotBoxD.Isolation;

namespace DotArena.Server.Plugins.Lifecycle;

/// <summary>How plugin workers are started (configuration <c>DotArena:WorkerIsolation</c>).</summary>
public enum WorkerIsolationMode
{
    /// <summary>
    /// Decide once, when the host starts: use the OS sandbox if this machine passes its preflight, otherwise run every
    /// worker as a plain process and say so. Once the sandbox is chosen a failed launch fails closed, exactly as in
    /// <see cref="Required"/>; a plugin can never turn a failed sandbox launch into a plain process.
    /// </summary>
    Auto,

    /// <summary>Always use the OS sandbox; a worker that cannot be isolated is not started. The default.</summary>
    Required,

    /// <summary>Plain child processes (development and debugging). Never use with plugins you do not trust.</summary>
    Off
}

/// <summary>
/// The host's choice of worker isolation, made once at startup and never changed by a launch. On Windows
/// DotBoxD.Isolation uses a Less Privileged AppContainer; on Linux it needs bubblewrap, seccomp, an unprivileged host
/// and a delegated cgroup v2 parent (with the memory, pids and cpu controllers) in <c>DOTBOXD_WORKER_CGROUP_PARENT</c>.
/// </summary>
public sealed class WorkerIsolation
{
    private const string CgroupVariable = "DOTBOXD_WORKER_CGROUP_PARENT";

    private WorkerIsolation(WorkerIsolationMode mode, WorkerSupervisor? supervisor, string status)
    {
        Mode = mode;
        Supervisor = supervisor;
        Status = status;
    }

    public WorkerIsolationMode Mode { get; }

    /// <summary>The sandbox launcher, or <see langword="null"/> when workers run as plain processes.</summary>
    public WorkerSupervisor? Supervisor { get; }

    /// <summary>A short description for the operator page.</summary>
    public string Status { get; }

    public static WorkerIsolation Create(WorkerIsolationMode mode)
    {
        var cgroupParent = Environment.GetEnvironmentVariable(CgroupVariable);
        return Create(mode, () => WorkerIsolationBackendFactory.CreateDefault(new LinuxBubblewrapOptions { CgroupParentPath = cgroupParent }), cgroupParent);
    }

    internal static WorkerIsolation Create(WorkerIsolationMode mode, Func<IWorkerIsolationBackend> createBackend, string? cgroupParent)
    {
        if (mode == WorkerIsolationMode.Off)
        {
            return new WorkerIsolation(mode, null, "off: plain worker processes");
        }

        var backend = createBackend();
        if (Unavailable(backend, cgroupParent) is { } reason)
        {
            return mode == WorkerIsolationMode.Required
                ? throw new WorkerIsolationUnavailableException(
                    "Worker isolation is required, but " + reason + ". Set DotArena:WorkerIsolation to Off to run " +
                    "trusted plugins as plain processes on a development machine.")
                : new WorkerIsolation(mode, null, "unavailable: " + reason + "; plain worker processes");
        }

        RemoveOrphans(backend);
        var platform = OperatingSystem.IsWindows() ? "Less Privileged AppContainer + Job Object" : "bubblewrap + cgroup";
        return new WorkerIsolation(mode, new WorkerSupervisor(backend), "on: " + platform);
    }

    // A host that was killed leaves its workers' AppContainer profiles, their data folders and the read grants on
    // the plugin directories behind. Nothing else removes them, so every start clears what earlier hosts left.
    private static void RemoveOrphans(IWorkerIsolationBackend backend)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 16299) || backend is not WindowsAppContainerBackend windows)
        {
            return;
        }

        try
        {
            windows.RemoveOrphanedResources();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException
            or System.ComponentModel.Win32Exception)
        {
            Console.Error.WriteLine("[dotarena] could not remove leftovers of an earlier run: " + ex.Message);
        }
    }

    // The backend's own preflight (on Linux: bubblewrap present, seccomp available, not root), plus the cgroup parent
    // the Linux backend needs but does not check until launch.
    private static string? Unavailable(IWorkerIsolationBackend backend, string? cgroupParent)
    {
        if (!backend.IsSupported(new IsolationProfile("dotarena-preflight")))
        {
            return OperatingSystem.IsLinux()
                ? "this machine has no usable OS sandbox (Linux needs bubblewrap, seccomp and an unprivileged host)"
                : "this machine has no OS sandbox";
        }

        return OperatingSystem.IsLinux() && string.IsNullOrEmpty(cgroupParent)
            ? "Linux workers need a delegated cgroup v2 parent in " + CgroupVariable
            : null;
    }
}
