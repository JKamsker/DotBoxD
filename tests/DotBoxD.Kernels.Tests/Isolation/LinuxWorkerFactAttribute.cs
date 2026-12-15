using DotBoxD.Capabilities;
using DotBoxD.Isolation;

namespace DotBoxD.Kernels.Tests.Isolation;

/// <summary>
/// Runs a Linux worker isolation test, reporting it as skipped where the OS prerequisites are absent.
/// CI sets <c>DOTBOXD_REQUIRE_WORKER_ISOLATION=1</c> on Linux so missing prerequisites fail instead.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class LinuxWorkerFactAttribute : FactAttribute
{
    /// <summary>False for tests that only exercise pre-launch validation and need no delegated cgroup.</summary>
    public bool RequiresCgroup { get; set; } = true;

    public override string? Skip
    {
        get => base.Skip ?? LinuxWorkerEnvironment.SkipReason(RequiresCgroup);
        set => base.Skip = value;
    }
}

internal static class LinuxWorkerEnvironment
{
    public const string CgroupVariable = "DOTBOXD_WORKER_CGROUP_PARENT";

    public static string? CgroupParent =>
        Environment.GetEnvironmentVariable(CgroupVariable) is { Length: > 0 } parent ? parent : null;

    public static LinuxBubblewrapBackend CreateBackend() => new(new LinuxBubblewrapOptions { CgroupParentPath = CgroupParent });

    public static string? SkipReason(bool requiresCgroup)
    {
        if (!OperatingSystem.IsLinux())
            return "Linux worker isolation tests run on Linux only.";
        if (Environment.GetEnvironmentVariable("DOTBOXD_REQUIRE_WORKER_ISOLATION") == "1")
            return null;
        if (!new LinuxBubblewrapBackend().IsSupported(new IsolationProfile("probe")))
            return "bubblewrap, prlimit, bash or libseccomp is unavailable, or the host runs as root.";
        return requiresCgroup && CgroupParent is null
            ? $"Set {CgroupVariable} to a delegated cgroup v2 directory to run cgroup-enforced worker tests."
            : null;
    }

    /// <summary>Returns the cgroup v2 directory that currently holds <paramref name="processId"/>.</summary>
    public static string CgroupOf(int processId)
    {
        var line = File.ReadLines($"/proc/{processId}/cgroup").Single(entry => entry.StartsWith("0::", StringComparison.Ordinal));
        return "/sys/fs/cgroup" + line[3..];
    }

    public static IsolationProfile ShellProfile(TimeSpan lifetime, string name = "boundary", int maxProcesses = 32,
        long maxMemoryBytes = 512L * 1024 * 1024) =>
        new(name, AllowedReadPaths: ["/usr/bin"], MaxLifetime: lifetime, MaxProcesses: maxProcesses, MaxMemoryBytes: maxMemoryBytes)
        {
            RequireAuthenticatedIpc = false
        };

    public static WorkerLaunchRequest Shell(string script, string id = "boundary") =>
        new(new PluginIdentity(id, "1"), "/usr/bin/sh", ["-c", script]);

    public static async Task<(int ExitCode, string Output)> RunAsync(WorkerProcess worker)
    {
        using var output = new StreamReader(worker.StandardOutput);
        using var error = new StreamReader(worker.StandardError);
        var stdout = output.ReadToEndAsync();
        var stderr = error.ReadToEndAsync();
        var exitCode = await worker.WaitForExitAsync();
        return (exitCode, (await stdout) + (await stderr));
    }
}
