using System.Globalization;

namespace DotBoxD.Isolation;

/// <summary>One worker's child cgroup below a host-delegated cgroup v2 parent.</summary>
internal sealed class LinuxCgroup : IDisposable
{
    private const long CpuPeriodMicroseconds = 100_000;
    private readonly object _gate = new();
    private readonly string _path;
    private bool _removed;

    private LinuxCgroup(string path) => _path = path;

    /// <summary>The file the launch wrapper writes its own PID to before it executes bubblewrap.</summary>
    public string ProcsPath => Path.Combine(_path, "cgroup.procs");

    public static LinuxCgroup Create(LinuxBubblewrapOptions options, IsolationProfile profile)
    {
        var parent = options.CgroupParentPath!;
        if (!Path.IsPathFullyQualified(parent) || !File.Exists(Path.Combine(parent, "cgroup.controllers")))
        {
            throw Unavailable($"The worker cgroup parent '{parent}' is not a cgroup v2 directory.");
        }

        var maxCpus = profile.MaxCpus ?? options.MaxCpus;
        ValidateCpus(maxCpus);
        EnableControllers(parent, maxCpus is null ? ["memory", "pids"] : ["memory", "pids", "cpu"]);
        var path = Path.Combine(parent, "dotboxd-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw Unavailable($"Cannot create a worker cgroup below '{parent}'. Delegate it to the host user.");
        }

        var cgroup = new LinuxCgroup(path);
        try
        {
            cgroup.Configure(profile, maxCpus);
            return cgroup;
        }
        catch
        {
            cgroup.Dispose();
            throw;
        }
    }

    /// <summary>Kills every task in the cgroup, including descendants that escaped the monitor.</summary>
    public void Kill()
    {
        try
        {
            var killFile = Path.Combine(_path, "cgroup.kill");
            if (File.Exists(killFile))
            {
                File.WriteAllText(killFile, "1");
                return;
            }

            // Kernels before 5.14 lack cgroup.kill. The filter denies fork, so a few passes suffice.
            for (var pass = 0; pass < 8; pass++)
            {
                var pids = ReadPids();
                if (pids.Count == 0)
                    return;
                foreach (var pid in pids)
                    _ = LinuxNative.Kill(pid, LinuxNative.SigKill);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The cgroup was already removed.
        }
    }

    public WorkerResourceUsage? Sample()
    {
        try
        {
            var pids = ReadPids();
            if (pids.Count == 0)
                return null;
            var memory = long.Parse(File.ReadAllText(Path.Combine(_path, "memory.current")).Trim(), CultureInfo.InvariantCulture);
            long cpu = 0;
            foreach (var line in File.ReadLines(Path.Combine(_path, "cpu.stat")))
            {
                if (line.StartsWith("usage_usec ", StringComparison.Ordinal))
                    cpu = long.Parse(line.AsSpan(11), NumberStyles.None, CultureInfo.InvariantCulture);
            }

            return new WorkerResourceUsage(TimeSpan.FromMicroseconds(cpu), memory, pids.Count);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or OverflowException)
        {
            return null;
        }
    }

    /// <summary>Kills remaining tasks and removes the cgroup once it is empty, waiting at most <paramref name="timeout"/>.</summary>
    public void Remove(TimeSpan timeout)
    {
        lock (_gate)
        {
            if (_removed)
                return;
            Kill();
            var deadline = DateTime.UtcNow + timeout;
            while (true)
            {
                try
                {
                    Directory.Delete(_path);
                    _removed = true;
                    return;
                }
                catch (DirectoryNotFoundException)
                {
                    _removed = true;
                    return;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // Tasks are still exiting.
                }

                if (DateTime.UtcNow >= deadline)
                    return;
                Thread.Sleep(10);
            }
        }
    }

    public void Dispose() => Remove(TimeSpan.FromSeconds(2));

    private void Configure(IsolationProfile profile, double? maxCpus)
    {
        try
        {
            Write("memory.max", profile.MaxMemoryBytes.ToString(CultureInfo.InvariantCulture));
            if (File.Exists(Path.Combine(_path, "memory.swap.max")))
            {
                Write("memory.swap.max", "0");
            }
            else if (IsSwapActive())
            {
                throw Unavailable("Swap is active but the kernel cannot bound worker swap usage.");
            }

            Write("memory.oom.group", "1");
            Write("pids.max", profile.MaxProcesses.ToString(CultureInfo.InvariantCulture));
            if (maxCpus is { } cpus)
            {
                var quota = Math.Max(1000, (long)Math.Ceiling(cpus * CpuPeriodMicroseconds));
                Write("cpu.max", FormattableString.Invariant($"{quota} {CpuPeriodMicroseconds}"));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw Unavailable("Cannot apply the worker cgroup limits.");
        }
    }

    private void Write(string name, string value) => File.WriteAllText(Path.Combine(_path, name), value);

    private List<int> ReadPids()
    {
        var pids = new List<int>();
        foreach (var line in File.ReadLines(ProcsPath))
        {
            if (int.TryParse(line, NumberStyles.None, CultureInfo.InvariantCulture, out var pid))
                pids.Add(pid);
        }

        return pids;
    }

    private static void EnableControllers(string parent, string[] required)
    {
        try
        {
            var available = File.ReadAllText(Path.Combine(parent, "cgroup.controllers")).Split(' ', StringSplitOptions.TrimEntries);
            if (required.FirstOrDefault(name => !available.Contains(name, StringComparer.Ordinal)) is { } missing)
            {
                throw Unavailable($"The worker cgroup parent does not offer the {missing} controller.");
            }

            var subtree = Path.Combine(parent, "cgroup.subtree_control");
            var enabled = File.ReadAllText(subtree).Split(' ', StringSplitOptions.TrimEntries);
            var pending = required.Where(name => !enabled.Contains(name, StringComparer.Ordinal)).ToArray();
            if (pending.Length > 0)
            {
                File.WriteAllText(subtree, string.Join(' ', pending.Select(name => "+" + name)));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw Unavailable(
                $"Cannot enable the {string.Join(", ", required)} controllers below the worker cgroup parent. " +
                "It must be delegated to the host user and contain no processes.");
        }
    }

    internal static void ValidateCpus(double? maxCpus)
    {
        if (maxCpus is { } cpus && (!double.IsFinite(cpus) || cpus <= 0 || cpus > 4096))
        {
            throw new ArgumentOutOfRangeException(nameof(maxCpus), "MaxCpus must be a positive, finite CPU count.");
        }
    }

    private static bool IsSwapActive()
        => File.Exists("/proc/swaps") && File.ReadLines("/proc/swaps").Skip(1).Any(line => line.Length > 0);

    private static WorkerIsolationUnavailableException Unavailable(string message) => new(message);
}
