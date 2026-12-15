namespace DotBoxD.Isolation;

/// <summary>Selects the platform backend without ever falling back to an ordinary process.</summary>
public static class WorkerIsolationBackendFactory
{
    /// <summary>
    /// Creates the platform backend with default options. On Linux the default has no cgroup parent,
    /// so launches fail closed; use <see cref="CreateDefault(LinuxBubblewrapOptions)"/> there.
    /// </summary>
    public static IWorkerIsolationBackend CreateDefault() => CreateDefault(new LinuxBubblewrapOptions());

    /// <summary>Creates the platform backend, configuring the Linux backend with <paramref name="linuxOptions"/>.</summary>
    public static IWorkerIsolationBackend CreateDefault(LinuxBubblewrapOptions linuxOptions)
    {
        ArgumentNullException.ThrowIfNull(linuxOptions);
        if (OperatingSystem.IsLinux())
        {
            return new LinuxBubblewrapBackend(linuxOptions);
        }

        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 16299))
        {
            return new WindowsAppContainerBackend();
        }

        var platform = "this operating system";
        return new UnsupportedBackend($"No supported worker isolation backend is registered for {platform}.");
    }

    private sealed class UnsupportedBackend(string reason) : IWorkerIsolationBackend
    {
        public bool IsSupported(IsolationProfile profile) => false;

        public ValueTask<WorkerProcess> LaunchAsync(
            WorkerLaunchRequest request,
            IsolationProfile profile,
            CancellationToken cancellationToken = default)
            => ValueTask.FromException<WorkerProcess>(new WorkerIsolationUnavailableException(reason));
    }
}
