using System.Diagnostics;

namespace DotBoxD.Isolation;

/// <summary>Linux backend using bubblewrap namespaces. It refuses to downgrade to an ordinary process.</summary>
public sealed class LinuxBubblewrapBackend : IWorkerIsolationBackend
{
    public bool IsSupported(IsolationProfile profile)
        => LinuxWorkerFilter.IsSupported() &&
           profile is not null &&
           FindBubblewrap() is not null &&
           FindPrlimit() is not null;

    public async ValueTask<WorkerProcess> LaunchAsync(
        WorkerLaunchRequest request,
        IsolationProfile profile,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(profile);
        cancellationToken.ThrowIfCancellationRequested();
        if (!LinuxWorkerFilter.IsSupported() ||
            FindBubblewrap() is not { } bubblewrap ||
            FindPrlimit() is not { } prlimit)
        {
            throw new WorkerIsolationUnavailableException("Linux bubblewrap isolation is unavailable.");
        }

        ValidateRequest(request, profile);
        var startInfo = new ProcessStartInfo
        {
            FileName = bubblewrap,
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        using var filter = LinuxWorkerFilter.Create();
        startInfo.ArgumentList.Add("--seccomp");
        startInfo.ArgumentList.Add(filter.GetClientHandleAsString());
        startInfo.Environment.Clear();
        if (request.Authenticator is { } authenticator)
        {
            startInfo.Environment["DOTBOXD_WORKER_AUTH"] = authenticator.ExportToken();
        }
        foreach (var argument in BuildArguments(request, profile, prlimit))
        {
            startInfo.ArgumentList.Add(argument);
        }

        return await StartSupervisedAsync(startInfo, profile.EffectiveMaxLifetime).ConfigureAwait(false);
    }

    private static Task<WorkerProcess> StartSupervisedAsync(ProcessStartInfo startInfo, TimeSpan lifetime)
    {
        // Linux parent-death signals follow the creating thread. A pool thread can retire while
        // its worker is still healthy, so keep the launching thread alive until bubblewrap exits.
        var started = new TaskCompletionSource<WorkerProcess>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                var process = Process.Start(startInfo) ?? throw new WorkerLaunchException("bubblewrap did not start.");
                started.SetResult(new WorkerProcess(process, lifetime, LinuxWorkerAccounting.Sample));
                process.WaitForExit();
            }
            catch (Exception ex)
            {
                started.TrySetException(new WorkerLaunchException("Failed to supervise the isolated worker.", ex));
            }
        })
        {
            IsBackground = true,
            Name = "DotBoxD worker supervisor"
        };
        thread.Start();
        return started.Task;
    }

    private static IEnumerable<string> BuildArguments(
        WorkerLaunchRequest request,
        IsolationProfile profile,
        string prlimit)
    {
        yield return "--die-with-parent";
        foreach (var (name, value) in request.EnvironmentVariables)
        {
            yield return "--setenv";
            yield return name;
            yield return value;
        }
        yield return "--new-session";
        yield return "--unshare-user";
        yield return "--disable-userns";
        yield return "--uid";
        yield return "65534";
        yield return "--gid";
        yield return "65534";
        yield return "--unshare-pid";
        yield return "--unshare-uts";
        yield return "--unshare-ipc";
        yield return "--cap-drop";
        yield return "ALL";
        if (profile.RequireNetworkIsolation)
        {
            yield return "--unshare-net";
        }

        yield return "--proc";
        yield return "/proc";
        yield return "--dev";
        yield return "/dev";
        yield return "--ro-bind";
        yield return prlimit;
        yield return prlimit;
        yield return "--ro-bind";
        yield return "/usr/lib";
        yield return "/usr/lib";
        if (Directory.Exists("/lib"))
        {
            yield return "--ro-bind";
            yield return "/lib";
            yield return "/lib";
        }

        if (Directory.Exists("/lib64"))
        {
            yield return "--ro-bind";
            yield return "/lib64";
            yield return "/lib64";
        }

        yield return "--size";
        yield return "16777216";
        yield return "--tmpfs";
        yield return "/tmp";
        foreach (var path in profile.ReadPaths)
        {
            yield return "--ro-bind";
            yield return path;
            yield return path;
        }

        foreach (var path in profile.WritePaths)
        {
            yield return "--bind";
            yield return path;
            yield return path;
        }

        if (profile.WorkingDirectory is { } workingDirectory)
        {
            yield return "--chdir";
            yield return workingDirectory;
        }

        yield return "--";
        yield return prlimit;
        yield return "--as=" + profile.MaxMemoryBytes.ToString(System.Globalization.CultureInfo.InvariantCulture);
        yield return "--nproc=" + profile.MaxProcesses.ToString(System.Globalization.CultureInfo.InvariantCulture);
        yield return "--core=0";
        yield return "--nofile=256";
        yield return "--cpu=" + ((long)Math.Ceiling(profile.EffectiveMaxCpuTime.TotalSeconds))
            .ToString(System.Globalization.CultureInfo.InvariantCulture);
        yield return "--";
        yield return request.ExecutablePath;
        foreach (var argument in request.Args)
        {
            yield return argument;
        }
    }

    private static void ValidateRequest(WorkerLaunchRequest request, IsolationProfile profile)
    {
        var executable = Path.GetFullPath(request.ExecutablePath);
        if (!Path.IsPathFullyQualified(request.ExecutablePath) || !File.Exists(executable))
        {
            throw new WorkerLaunchException("Worker executable does not exist.");
        }

        if (!profile.ReadPaths.Any(path => IsWithin(path, executable)))
        {
            throw new WorkerLaunchException("Worker executable is not within an explicitly readable path.");
        }

        ValidateLimits(request, profile);
        ValidateMounts(profile);
        if (profile.WorkingDirectory is { } workingDirectory && !Directory.Exists(workingDirectory))
        {
            throw new WorkerLaunchException("Worker working directory does not exist.");
        }
    }

    private static void ValidateMounts(IsolationProfile profile)
    {
        foreach (var path in profile.ReadPaths.Concat(profile.WritePaths))
        {
            if (path == "/" || IsWithin("/proc", path) || IsWithin("/sys", path) || IsWithin("/dev", path) ||
                IsWithin("/run", path) || IsWithin("/var/run", path) || !Path.Exists(path))
            {
                throw new WorkerLaunchException("A requested mount is unavailable or exposes a reserved host path.");
            }
        }

        if (profile.WritePaths.Any(path => !Directory.Exists(path)))
        {
            throw new WorkerLaunchException("Writable mounts must be dedicated scratch directories.");
        }
    }

    private static void ValidateLimits(WorkerLaunchRequest request, IsolationProfile profile)
    {
        if (profile.MaxMemoryBytes < 1 || profile.MaxProcesses < 1 ||
            profile.EffectiveMaxLifetime <= TimeSpan.Zero || profile.EffectiveMaxLifetime.TotalMilliseconds > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(profile), "Worker limits must be positive.");
        }

        if (profile.EffectiveMaxCpuTime <= TimeSpan.Zero ||
            profile.EffectiveMaxCpuTime.TotalSeconds > uint.MaxValue ||
            request.EnvironmentVariables.ContainsKey("DOTBOXD_WORKER_AUTH"))
        {
            throw new ArgumentOutOfRangeException(nameof(profile), "Worker CPU limits or reserved environment variables are invalid.");
        }
    }

    private static bool IsWithin(string root, string path)
    {
        var normalizedRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var normalizedPath = Path.GetFullPath(path);
        return normalizedPath.StartsWith(normalizedRoot, StringComparison.Ordinal) ||
            string.Equals(normalizedPath, normalizedRoot.TrimEnd(Path.DirectorySeparatorChar), StringComparison.Ordinal);
    }

    private static string? FindBubblewrap() => File.Exists("/usr/bin/bwrap") ? "/usr/bin/bwrap" : null;

    private static string? FindPrlimit() => File.Exists("/usr/bin/prlimit") ? "/usr/bin/prlimit" : null;
}
