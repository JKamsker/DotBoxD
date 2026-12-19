using System.Diagnostics;
using DotBoxD.Capabilities;
using DotBoxD.Isolation;

namespace DotBoxD.Kernels.Tests.Isolation;

public sealed class WorkerSupervisorStartupCancellationSurpriseTests
{
    [Fact]
    public async Task StartAsyncRejectsAndDisposesWorkerWhenLaunchCancelsStartup()
    {
        using var callerCancellation = new CancellationTokenSource();
        var backend = new CancellingBackend(callerCancellation);
        var supervisor = new WorkerSupervisor(backend);
        var identity = new PluginIdentity("worker.cancellation", "1.0.0");
        var request = new WorkerLaunchRequest(identity, "/bin/true");
        var profile = new IsolationProfile("unauthenticated") { RequireAuthenticatedIpc = false };

        try
        {
            await Assert.ThrowsAsync<OperationCanceledException>(() =>
                supervisor.StartAsync(request, profile, callerCancellation.Token).AsTask());

            Assert.NotNull(backend.LaunchedProcess);
            await Assert.ThrowsAsync<ObjectDisposedException>(() =>
                backend.LaunchedProcess!.WaitForExitAsync().AsTask());
            Assert.Null(supervisor.GetUsage(identity.Id));
        }
        finally
        {
            await supervisor.StopAllAsync();
            if (backend.LaunchedProcess is not null)
            {
                await backend.LaunchedProcess.DisposeAsync();
            }
        }
    }

    private sealed class CancellingBackend(CancellationTokenSource callerCancellation) : IWorkerIsolationBackend
    {
        public WorkerProcess? LaunchedProcess { get; private set; }

        public bool IsSupported(IsolationProfile profile) => true;

        public ValueTask<WorkerProcess> LaunchAsync(
            WorkerLaunchRequest request,
            IsolationProfile profile,
            CancellationToken cancellationToken = default)
        {
            var startInfo = OperatingSystem.IsWindows()
                ? new ProcessStartInfo("cmd.exe")
                : new ProcessStartInfo("/bin/sh");
            startInfo.UseShellExecute = false;
            if (OperatingSystem.IsWindows())
            {
                startInfo.ArgumentList.Add("/c");
                startInfo.ArgumentList.Add("ping -n 30 127.0.0.1 > nul");
            }
            else
            {
                startInfo.ArgumentList.Add("-c");
                startInfo.ArgumentList.Add("sleep 30");
            }

            var process = Process.Start(startInfo) ?? throw new InvalidOperationException("Failed to start test worker.");
            LaunchedProcess = new WorkerProcess(
                process,
                TimeSpan.FromMinutes(1),
                _ => new WorkerResourceUsage(TimeSpan.Zero, 1, 1));
            callerCancellation.Cancel();
            return ValueTask.FromResult(LaunchedProcess);
        }
    }
}
