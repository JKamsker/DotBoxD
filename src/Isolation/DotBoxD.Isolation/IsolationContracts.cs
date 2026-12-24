using DotBoxD.Capabilities;

namespace DotBoxD.Isolation;

/// <summary>Explicit restrictions requested for a native plugin worker.</summary>
public sealed record IsolationProfile(
    string Name,
    bool RequireNetworkIsolation = true,
    IReadOnlyList<string>? AllowedReadPaths = null,
    IReadOnlyList<string>? AllowedWritePaths = null,
    string? WorkingDirectory = null,
    long MaxMemoryBytes = 512L * 1024 * 1024,
    int MaxProcesses = 32,
    TimeSpan? MaxLifetime = null)
{
    public IReadOnlyList<string> AllowedReadPaths { get; } = SnapshotPaths(AllowedReadPaths);
    public IReadOnlyList<string> AllowedWritePaths { get; } = SnapshotPaths(AllowedWritePaths);
    public IReadOnlyList<string> ReadPaths => AllowedReadPaths;
    public IReadOnlyList<string> WritePaths => AllowedWritePaths;

    /// <summary>Requires a session-bound startup handshake before worker RPC is admitted.</summary>
    public bool RequireAuthenticatedIpc { get; init; } = true;

    /// <summary>CPU time limit applied by the isolation backend.</summary>
    public TimeSpan? MaxCpuTime { get; init; } = TimeSpan.FromMinutes(1);

    public TimeSpan EffectiveMaxCpuTime => MaxCpuTime ?? TimeSpan.FromMinutes(1);

    /// <summary>
    /// CPUs the worker may use at once, for example 0.5 or 2. The OS enforces it whatever the worker does with its
    /// threads and priorities: a cgroup CPU quota on Linux (which needs the cpu controller in the delegated parent)
    /// and a Job Object hard rate cap on Windows, as a share of all the machine's processors (it fails to launch
    /// where Dynamic Fair Share Scheduling forbids rate control). <see langword="null"/> leaves the rate
    /// unbounded, so a worker that spins every thread, at whatever priority it gives them, competes with the host
    /// for every core; only <see cref="MaxCpuTime"/> then ends it.
    /// </summary>
    public double? MaxCpus { get; init; }

    /// <summary>
    /// Bytes the worker may store in the sandbox's own scratch space, which is all the writable storage it has
    /// besides <see cref="AllowedWritePaths"/> (those are the host's to bound). On Linux that is <c>/tmp</c>, a
    /// tmpfs of this size (rounded down to whole pages, read-only and empty when that leaves nothing) that also
    /// counts toward <see cref="MaxMemoryBytes"/>. On Windows it is the AppContainer's data folder (the worker's
    /// <c>TEMP</c>, <c>LOCALAPPDATA</c> and <c>APPDATA</c>): 0 takes away the worker's write access to it, and a
    /// positive cap is refused, because Windows gives a host without administrator rights no way to bound a
    /// folder's size that a hostile worker cannot evade. A launch fails if the cap cannot be applied.
    /// <see langword="null"/> keeps each backend's default: a 16 MiB tmpfs on Linux and a writable, unbounded
    /// folder on Windows.
    /// </summary>
    public long? MaxScratchBytes { get; init; }

    public TimeSpan EffectiveMaxLifetime => MaxLifetime ?? TimeSpan.FromMinutes(5);

    private static IReadOnlyList<string> SnapshotPaths(IReadOnlyList<string>? paths)
    {
        if (paths is null || paths.Count == 0)
        {
            return Array.Empty<string>();
        }

        var snapshot = new string[paths.Count];
        for (var index = 0; index < paths.Count; index++)
        {
            snapshot[index] = Path.GetFullPath(paths[index]);
        }

        return Array.AsReadOnly(snapshot);
    }
}

/// <summary>Host-authenticated worker launch request.</summary>
public sealed record WorkerLaunchRequest(
    PluginIdentity Identity,
    string ExecutablePath,
    IReadOnlyList<string>? Arguments = null,
    IReadOnlyDictionary<string, string>? Environment = null)
{
    public IReadOnlyList<string> Arguments { get; } = Arguments is null
        ? Array.Empty<string>()
        : Array.AsReadOnly(Arguments.ToArray());

    public IReadOnlyDictionary<string, string> Environment { get; } =
        new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(
            Environment is null ? new Dictionary<string, string>(StringComparer.Ordinal) : new Dictionary<string, string>(Environment, StringComparer.Ordinal));

    public IReadOnlyList<string> Args => Arguments;
    public IReadOnlyDictionary<string, string> EnvironmentVariables => Environment;

    /// <summary>Host-created session that the worker must prove during startup.</summary>
    public CapabilitySession? Session { get; init; }

    /// <summary>Host-held authenticator used for the startup proof.</summary>
    public WorkerIpcAuthenticator? Authenticator { get; init; }
}

public interface IWorkerIsolationBackend
{
    bool IsSupported(IsolationProfile profile);

    ValueTask<WorkerProcess> LaunchAsync(
        WorkerLaunchRequest request,
        IsolationProfile profile,
        CancellationToken cancellationToken = default);
}

public sealed class WorkerIsolationUnavailableException(string message) : Exception(message);

public sealed class WorkerLaunchException(string message, Exception? innerException = null)
    : Exception(message, innerException);

/// <summary>Host-wide rules <see cref="WorkerSupervisor"/> applies before any backend sees a launch.</summary>
public sealed record WorkerSupervisorOptions
{
    /// <summary>
    /// Absolute host paths no worker may see, such as broker private storage roots. A launch fails when
    /// any worker path equals, lies inside or contains one of them after links are resolved.
    /// </summary>
    public IReadOnlyList<string> DeniedPaths { get; init; } = [];
}
