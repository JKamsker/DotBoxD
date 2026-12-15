namespace DotBoxD.Isolation;

/// <summary>
/// Backend-independent guard that keeps host-private paths, such as a broker's private storage root,
/// out of every worker mount. <see cref="WorkerSupervisor"/> applies it for
/// <see cref="WorkerSupervisorOptions.DeniedPaths"/>. Hosts that call a backend directly can call it
/// themselves before <see cref="IWorkerIsolationBackend.LaunchAsync"/>.
/// </summary>
public static class WorkerPathPolicy
{
    /// <summary>
    /// Throws <see cref="WorkerLaunchException"/> when a read path, write path, working directory or
    /// the executable equals, lies inside or contains a denied path. Both sides are compared after
    /// resolving symbolic links and junctions. Hard links and other bind mounts of a denied tree are
    /// not detectable here and must be prevented by the host.
    /// </summary>
    public static void EnsureNotDenied(WorkerLaunchRequest request, IsolationProfile profile, IEnumerable<string> deniedPaths)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(deniedPaths);
        var denied = deniedPaths.Select(path => Path.IsPathFullyQualified(path)
                ? CanonicalPath.Resolve(path)
                : throw new ArgumentException("Denied worker paths must be absolute.", nameof(deniedPaths)))
            .ToArray();
        if (denied.Length == 0)
        {
            return;
        }

        IEnumerable<string> exposed = [.. profile.ReadPaths, .. profile.WritePaths, request.ExecutablePath];
        if (profile.WorkingDirectory is { } workingDirectory)
        {
            exposed = exposed.Append(workingDirectory);
        }

        foreach (var path in exposed)
        {
            var canonical = CanonicalPath.Resolve(path);
            if (denied.Any(entry => CanonicalPath.Overlaps(canonical, entry)))
            {
                throw new WorkerLaunchException($"Worker path '{path}' overlaps a host-denied path.");
            }
        }
    }
}
