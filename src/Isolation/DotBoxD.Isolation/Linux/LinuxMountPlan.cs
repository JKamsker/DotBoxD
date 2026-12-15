using Microsoft.Win32.SafeHandles;

namespace DotBoxD.Isolation;

/// <summary>One validated bind mount pinned by an O_PATH descriptor.</summary>
internal sealed record LinuxMount(SafeFileHandle Handle, string Path, bool Writable);

/// <summary>
/// Validates the profile's read and write paths and pins each one with a descriptor opened without
/// following symbolic links. Bubblewrap binds the descriptors, so a path swapped after validation
/// cannot redirect a mount.
/// </summary>
internal sealed class LinuxMountPlan : IDisposable
{
    private readonly List<LinuxMount> _mounts = [];

    private LinuxMountPlan()
    {
    }

    public IReadOnlyList<LinuxMount> Mounts => _mounts;

    public static LinuxMountPlan Open(IsolationProfile profile)
    {
        var reads = profile.ReadPaths.Select(Normalize).ToArray();
        var writes = profile.WritePaths.Select(Normalize).ToArray();
        foreach (var path in reads.Concat(writes))
        {
            LinuxReservedPaths.ThrowIfReserved(path);
        }

        // A writable tree is attacker-controlled for later launches. Reading below it, or mounting
        // the same tree read-only, would let one worker prepare content for another mount.
        if (reads.Any(read => writes.Any(write => LinuxReservedPaths.IsSameOrWithin(read, write))))
        {
            throw new WorkerLaunchException("A read-only mount must not lie inside a writable mount.");
        }

        var plan = new LinuxMountPlan();
        try
        {
            foreach (var path in reads)
                plan.Add(path, writable: false);
            foreach (var path in writes)
                plan.Add(path, writable: true);
            return plan;
        }
        catch
        {
            plan.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        foreach (var mount in _mounts)
            mount.Handle.Dispose();
        _mounts.Clear();
    }

    private void Add(string path, bool writable)
    {
        var handle = LinuxNative.OpenPathNoSymlinks(path, out var errno);
        if (handle.IsInvalid)
        {
            handle.Dispose();
            throw errno switch
            {
                LinuxNative.Eloop => new WorkerLaunchException(
                    $"Mount source '{path}' contains a symbolic link. Pass its resolved path."),
                LinuxNative.Enosys => new WorkerIsolationUnavailableException(
                    "Linux worker isolation requires openat2 (Linux 5.6 or newer)."),
                _ => new WorkerLaunchException("A requested mount is unavailable or exposes a reserved host path."),
            };
        }

        _mounts.Add(new LinuxMount(handle, path, writable));
        var link = "/proc/self/fd/" + handle.DangerousGetHandle().ToInt32().ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (!string.Equals(new FileInfo(link).LinkTarget, path, StringComparison.Ordinal))
        {
            throw new WorkerLaunchException($"Mount source '{path}' changed while it was validated.");
        }

        if (writable && !Directory.Exists(link))
        {
            throw new WorkerLaunchException("Writable mounts must be dedicated scratch directories.");
        }
    }

    private static string Normalize(string path)
    {
        if (!Path.IsPathFullyQualified(path))
        {
            throw new WorkerLaunchException("Mount paths must be absolute.");
        }

        var full = Path.GetFullPath(path);
        return full.Length > 1 ? full.TrimEnd('/') : full;
    }
}
