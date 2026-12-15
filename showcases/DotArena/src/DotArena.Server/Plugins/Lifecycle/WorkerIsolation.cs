using DotBoxD.Isolation;

namespace DotArena.Server.Plugins.Lifecycle;

/// <summary>How plugin workers are started (configuration <c>DotArena:WorkerIsolation</c>).</summary>
public enum WorkerIsolationMode
{
    /// <summary>Use the OS sandbox when this machine supports it; otherwise start a plain process and say so.</summary>
    Auto,

    /// <summary>Always use the OS sandbox; a worker that cannot be isolated is not started.</summary>
    Required,

    /// <summary>Plain child processes (development and debugging).</summary>
    Off
}

/// <summary>
/// The host's choice of worker isolation. On Windows DotBoxD.Isolation uses a Less Privileged AppContainer; on Linux
/// it needs bubblewrap and a delegated cgroup v2 parent in <c>DOTBOXD_WORKER_CGROUP_PARENT</c> and fails closed
/// without one, which <see cref="WorkerIsolationMode.Auto"/> turns into a plain process.
/// </summary>
public sealed class WorkerIsolation
{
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
        if (mode == WorkerIsolationMode.Off)
        {
            return new WorkerIsolation(mode, null, "off: plain worker processes");
        }

        var cgroupParent = Environment.GetEnvironmentVariable("DOTBOXD_WORKER_CGROUP_PARENT");
        var available = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 16299) ||
            (OperatingSystem.IsLinux() && !string.IsNullOrEmpty(cgroupParent));
        if (!available)
        {
            const string reason = "no OS sandbox on this machine (Linux needs bubblewrap and DOTBOXD_WORKER_CGROUP_PARENT)";
            return mode == WorkerIsolationMode.Required
                ? throw new WorkerIsolationUnavailableException("Worker isolation is required, but there is " + reason + ".")
                : new WorkerIsolation(mode, null, "unavailable: " + reason + "; plain worker processes");
        }

        var backend = WorkerIsolationBackendFactory.CreateDefault(new LinuxBubblewrapOptions { CgroupParentPath = cgroupParent });
        var platform = OperatingSystem.IsWindows() ? "Less Privileged AppContainer + Job Object" : "bubblewrap + cgroup";
        return new WorkerIsolation(mode, new WorkerSupervisor(backend), "on: " + platform);
    }
}
