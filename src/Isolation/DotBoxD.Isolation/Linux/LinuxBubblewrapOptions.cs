namespace DotBoxD.Isolation;

/// <summary>Host configuration for <see cref="LinuxBubblewrapBackend"/>.</summary>
public sealed record LinuxBubblewrapOptions
{
    /// <summary>
    /// Absolute path of a delegated cgroup v2 directory. The backend creates one child cgroup per
    /// worker, joins it before bubblewrap runs and applies <c>memory.max</c>, <c>memory.swap.max</c>,
    /// <c>memory.oom.group</c> and <c>pids.max</c> from the profile. The directory must offer the
    /// memory and pids controllers, contain no processes itself, and share a host-writable ancestor
    /// with the host process's own cgroup so the host may move processes into its children.
    /// </summary>
    public string? CgroupParentPath { get; init; }

    /// <summary>
    /// Launches without a per-worker cgroup and relies only on per-process rlimits. Memory held in
    /// tmpfs, shared memory or memfd pages stays unbounded and the process limit counts every task
    /// of the host user. Never enable this for untrusted plugins.
    /// </summary>
    public bool AllowPerProcessLimitsOnly { get; init; }

    /// <summary>
    /// CPUs a worker may use, for example 0.5 or 2, when its profile does not set
    /// <see cref="IsolationProfile.MaxCpus"/> (a profile's own value wins, whichever is larger). Requires the cpu
    /// controller and a cgroup parent.
    /// </summary>
    public double? MaxCpus { get; init; }
}
