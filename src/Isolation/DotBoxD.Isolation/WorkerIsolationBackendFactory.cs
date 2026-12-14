namespace DotBoxD.Isolation;

/// <summary>Selects the platform backend without ever falling back to an ordinary process.</summary>
public static class WorkerIsolationBackendFactory
{
    public static IWorkerIsolationBackend CreateDefault()
    {
        if (OperatingSystem.IsLinux())
        {
            return new LinuxBubblewrapBackend();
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
