namespace DotBoxD.Isolation;

/// <summary>
/// Linux backend using bubblewrap namespaces, a seccomp filter and a per-worker cgroup v2. It
/// refuses to downgrade to an ordinary process and refuses to run without cgroup enforcement
/// unless <see cref="LinuxBubblewrapOptions.AllowPerProcessLimitsOnly"/> is set.
/// </summary>
public sealed class LinuxBubblewrapBackend : IWorkerIsolationBackend
{
    private readonly LinuxBubblewrapOptions _options;

    /// <summary>Creates a backend without cgroup configuration. Launches fail closed until one is supplied.</summary>
    public LinuxBubblewrapBackend()
        : this(new LinuxBubblewrapOptions())
    {
    }

    public LinuxBubblewrapBackend(LinuxBubblewrapOptions options)
        => _options = options ?? throw new ArgumentNullException(nameof(options));

    public bool IsSupported(IsolationProfile profile)
        => profile is { RequireNetworkIsolation: true } &&
           LinuxWorkerFilter.IsSupported() &&
           LinuxWorkerTools.Find() is not null &&
           !LinuxNative.IsRoot();

    public async ValueTask<WorkerProcess> LaunchAsync(
        WorkerLaunchRequest request,
        IsolationProfile profile,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(profile);
        cancellationToken.ThrowIfCancellationRequested();
        if (!LinuxWorkerFilter.IsSupported() || LinuxWorkerTools.Find() is not { } tools)
        {
            throw new WorkerIsolationUnavailableException("Linux bubblewrap isolation is unavailable.");
        }

        if (LinuxNative.IsRoot())
        {
            throw new WorkerIsolationUnavailableException(
                "The Linux worker backend refuses to run as root. Run the host as an unprivileged user.");
        }

        if (!profile.RequireNetworkIsolation)
        {
            throw new WorkerIsolationUnavailableException(
                "The Linux worker backend always isolates the network. RequireNetworkIsolation = false is not supported.");
        }

        if (_options.CgroupParentPath is null && !_options.AllowPerProcessLimitsOnly)
        {
            throw new WorkerIsolationUnavailableException(
                "Linux workers require a delegated cgroup v2 parent (LinuxBubblewrapOptions.CgroupParentPath). " +
                "Per-process limits alone leave shared memory and the process count unbounded.");
        }

        if (_options.CgroupParentPath is null && (profile.MaxCpus ?? _options.MaxCpus) is not null)
        {
            throw new WorkerIsolationUnavailableException(
                "A CPU limit (IsolationProfile.MaxCpus or LinuxBubblewrapOptions.MaxCpus) needs a delegated cgroup v2 " +
                "parent (LinuxBubblewrapOptions.CgroupParentPath); per-process limits cannot bound a worker's CPU rate.");
        }

        ValidateRequest(request, profile);
        using var mounts = LinuxMountPlan.Open(profile);
        var cgroup = _options.CgroupParentPath is null ? null : LinuxCgroup.Create(_options, profile);
        return await LinuxWorkerLauncher.StartAsync(tools, request, profile, mounts, cgroup, cancellationToken)
            .ConfigureAwait(false);
    }

    private static void ValidateRequest(WorkerLaunchRequest request, IsolationProfile profile)
    {
        var executable = Path.GetFullPath(request.ExecutablePath);
        if (!Path.IsPathFullyQualified(request.ExecutablePath) || !File.Exists(executable))
        {
            throw new WorkerLaunchException("Worker executable does not exist.");
        }

        if (!profile.ReadPaths.Any(path => LinuxReservedPaths.IsSameOrWithin(executable, Path.GetFullPath(path).TrimEnd('/'))))
        {
            throw new WorkerLaunchException("Worker executable is not within an explicitly readable path.");
        }

        if (profile.WorkingDirectory is { } workingDirectory &&
            (!Path.IsPathFullyQualified(workingDirectory) || !Directory.Exists(workingDirectory)))
        {
            throw new WorkerLaunchException("Worker working directory does not exist.");
        }

        ValidateLimits(request, profile);
    }

    private static void ValidateLimits(WorkerLaunchRequest request, IsolationProfile profile)
    {
        if (profile.MaxMemoryBytes < 1 || profile.MaxProcesses < 1 ||
            profile.EffectiveMaxLifetime <= TimeSpan.Zero || profile.EffectiveMaxLifetime.TotalMilliseconds > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(profile), "Worker limits must be positive.");
        }

        if (profile.MaxScratchBytes < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(profile), "MaxScratchBytes must be zero or positive.");
        }

        if (profile.EffectiveMaxCpuTime <= TimeSpan.Zero ||
            profile.EffectiveMaxCpuTime.TotalSeconds > uint.MaxValue ||
            request.EnvironmentVariables.ContainsKey("DOTBOXD_WORKER_AUTH"))
        {
            throw new ArgumentOutOfRangeException(nameof(profile), "Worker CPU limits or reserved environment variables are invalid.");
        }
    }
}
