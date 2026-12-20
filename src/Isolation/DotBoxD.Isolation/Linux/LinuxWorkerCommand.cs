using System.Diagnostics;
using System.Globalization;

namespace DotBoxD.Isolation;

/// <summary>Fixed host tools the Linux launcher executes. Only absolute system paths are trusted.</summary>
internal sealed record LinuxWorkerTools(string Bash, string Bubblewrap, string Prlimit)
{
    public static LinuxWorkerTools? Find()
    {
        var bash = File.Exists("/usr/bin/bash") ? "/usr/bin/bash" : File.Exists("/bin/bash") ? "/bin/bash" : null;
        return bash is not null && File.Exists("/usr/bin/bwrap") && File.Exists("/usr/bin/prlimit")
            ? new LinuxWorkerTools(bash, "/usr/bin/bwrap", "/usr/bin/prlimit")
            : null;
    }
}

/// <summary>Builds the host-side wrapper and bubblewrap command line for one worker.</summary>
internal static class LinuxWorkerCommand
{
    /// <summary>Exit status the wrapper uses when it cannot join the worker cgroup.</summary>
    public const int CgroupJoinFailed = 125;

    // Runs as the host user before bubblewrap. It joins the worker cgroup first, so every later
    // allocation and task is charged to it, then closes every descriptor except stdio and the
    // descriptors bubblewrap consumes. Paths and descriptor numbers arrive as positional
    // arguments and are never interpolated into the script.
    private const string Wrapper = """
        procs=$1 keep=" $2 "
        shift 2
        if [ -n "$procs" ]; then echo $$ > "$procs" || exit 125; fi
        for f in /proc/self/fd/*; do
          n=${f##*/}
          case $n in *[!0-9]*|0|1|2) continue ;; esac
          case $keep in *" $n "*) continue ;; esac
          exec {n}>&-
        done
        unset -v PWD OLDPWD _ procs keep f n
        exec "$@"
        """;

    public static ProcessStartInfo Create(
        LinuxWorkerTools tools,
        WorkerLaunchRequest request,
        IsolationProfile profile,
        LinuxWorkerDescriptors descriptors,
        string? cgroupProcs)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = tools.Bash,
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        startInfo.Environment.Clear();
        if (request.Authenticator is { } authenticator)
        {
            startInfo.Environment["DOTBOXD_WORKER_AUTH"] = authenticator.ExportToken();
        }

        foreach (var argument in (string[])["--noprofile", "--norc", "-c", Wrapper, "dotboxd-worker",
                     cgroupProcs ?? string.Empty, string.Join(' ', descriptors.Inherited), tools.Bubblewrap])
        {
            startInfo.ArgumentList.Add(argument);
        }

        foreach (var argument in BuildBubblewrapArguments(tools, request, profile, descriptors))
        {
            startInfo.ArgumentList.Add(argument);
        }

        return startInfo;
    }

    private static IEnumerable<string> BuildBubblewrapArguments(
        LinuxWorkerTools tools,
        WorkerLaunchRequest request,
        IsolationProfile profile,
        LinuxWorkerDescriptors descriptors)
    {
        yield return "--seccomp";
        yield return descriptors.Filter;
        yield return "--info-fd";
        yield return descriptors.Info;
        yield return "--die-with-parent";
        yield return "--unsetenv";
        yield return "SHLVL";
        // The filter denies inotify, so .NET file providers (configuration reload) must poll. A request may override it.
        yield return "--setenv";
        yield return "DOTNET_USE_POLLING_FILE_WATCHER";
        yield return "1";
        foreach (var (name, value) in request.EnvironmentVariables)
        {
            yield return "--setenv";
            yield return name;
            yield return value;
        }

        foreach (var argument in (string[])["--new-session", "--unshare-user", "--disable-userns", "--uid", "65534",
                     "--gid", "65534", "--unshare-pid", "--unshare-uts", "--unshare-ipc", "--unshare-net",
                     "--unshare-cgroup", "--cap-drop", "ALL", "--proc", "/proc", "--dev", "/dev",
                     "--ro-bind", tools.Prlimit, tools.Prlimit, "--ro-bind", "/usr/lib", "/usr/lib"])
        {
            yield return argument;
        }

        foreach (var library in (string[])["/lib", "/lib64"])
        {
            if (Directory.Exists(library))
            {
                yield return "--ro-bind";
                yield return library;
                yield return library;
            }
        }

        foreach (var argument in ScratchArguments(profile.MaxScratchBytes, Environment.SystemPageSize))
        {
            yield return argument;
        }

        foreach (var (descriptor, mount) in descriptors.Mounts)
        {
            yield return mount.Writable ? "--bind-fd" : "--ro-bind-fd";
            yield return descriptor;
            yield return mount.Path;
        }

        if (profile.WorkingDirectory is { } workingDirectory)
        {
            yield return "--chdir";
            yield return workingDirectory;
        }

        yield return "--";
        yield return tools.Prlimit;
        yield return "--as=" + profile.MaxMemoryBytes.ToString(CultureInfo.InvariantCulture);
        yield return "--nproc=" + profile.MaxProcesses.ToString(CultureInfo.InvariantCulture);
        yield return "--core=0";
        yield return "--nofile=256";
        // Counted per user and inherited from the host otherwise: pending signals and POSIX timers, POSIX message
        // queue bytes, and realtime priority (a realtime thread is not held back by the cgroup's CPU quota).
        yield return "--sigpending=1024";
        yield return "--msgqueue=0";
        yield return "--rtprio=0";
        yield return "--cpu=" + ((long)Math.Ceiling(profile.EffectiveMaxCpuTime.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
        yield return "--";
        yield return request.ExecutablePath;
        foreach (var argument in request.Args)
        {
            yield return argument;
        }
    }

    /// <summary>
    /// The worker's <c>/tmp</c>: a tmpfs of <see cref="IsolationProfile.MaxScratchBytes"/> (charged to the worker's
    /// memory cgroup), or an empty read-only one when the cap leaves nothing writable.
    /// </summary>
    internal static IReadOnlyList<string> ScratchArguments(long? maxScratchBytes, int pageSize)
        => ScratchLimit.LinuxTmpfsBytes(maxScratchBytes, pageSize) is { } bytes
            ? ["--size", bytes.ToString(CultureInfo.InvariantCulture), "--tmpfs", "/tmp"]
            : ["--tmpfs", "/tmp", "--remount-ro", "/tmp"];
}

/// <summary>Descriptor numbers handed to bubblewrap. Everything else is closed before it runs.</summary>
internal sealed record LinuxWorkerDescriptors(string Filter, string Info, IReadOnlyList<(string Descriptor, LinuxMount Mount)> Mounts)
{
    public IEnumerable<string> Inherited => new[] { Filter, Info }.Concat(Mounts.Select(mount => mount.Descriptor));
}
