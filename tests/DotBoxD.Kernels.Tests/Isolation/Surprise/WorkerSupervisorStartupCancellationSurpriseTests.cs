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

    [Fact]
    public async Task StartAsyncRejectsReplacementWhenCanceledWhileDisposingThePreviousWorker()
    {
        using var callerCancellation = new CancellationTokenSource();
        var backend = new ReplacementBackend(callerCancellation);
        var supervisor = new WorkerSupervisor(backend);
        var identity = new PluginIdentity("worker.replacement", "1.0.0");
        var request = new WorkerLaunchRequest(identity, "/bin/true");
        var profile = new IsolationProfile("unauthenticated") { RequireAuthenticatedIpc = false };

        try
        {
            await supervisor.StartAsync(request, profile);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                supervisor.StartAsync(request, profile, callerCancellation.Token).AsTask());

            Assert.Equal(2, backend.Launched.Count);
            await Assert.ThrowsAsync<ObjectDisposedException>(() => backend.Launched[1].WaitForExitAsync().AsTask());
            Assert.Null(supervisor.GetUsage(identity.Id));
        }
        finally
        {
            await supervisor.StopAllAsync();
            foreach (var worker in backend.Launched)
            {
                await worker.DisposeAsync();
            }
        }
    }

    [Fact]
    public async Task StartAsyncKeepsTheStartupFailureWhenCleanupAlsoFails()
    {
        var cleanupFailure = new InvalidOperationException("cleanup sentinel");
        var supervisor = new WorkerSupervisor(new FailingCleanupBackend(cleanupFailure));
        var identity = new PluginIdentity("worker.cleanup", "1.0.0");
        var request = new WorkerLaunchRequest(identity, "/bin/true")
        {
            Session = new CapabilitySession(identity, 1),
            Authenticator = WorkerIpcAuthenticator.CreateRandom()
        };

        var failure = await Assert.ThrowsAsync<WorkerAuthenticationException>(() =>
            supervisor.StartAsync(request, new IsolationProfile("cleanup")).AsTask());

        Assert.Same(cleanupFailure, failure.Data[WorkerSupervisor.CleanupFailureKey]);
    }

    private sealed class FailingCleanupBackend(Exception cleanupFailure) : IWorkerIsolationBackend, IDisposable
    {
        public bool IsSupported(IsolationProfile profile) => true;

        // The empty standard output ends the authentication exchange at once.
        public ValueTask<WorkerProcess> LaunchAsync(
            WorkerLaunchRequest request, IsolationProfile profile, CancellationToken cancellationToken = default)
            => ValueTask.FromResult(new WorkerProcess(StartLongRunningProcess(), TimeSpan.FromMinutes(1),
                null, new MemoryStream(), new MemoryStream(), new MemoryStream(), this));

        public void Dispose() => throw cleanupFailure;
    }

    private static Process StartLongRunningProcess()
    {
        var windows = OperatingSystem.IsWindows();
        var startInfo = new ProcessStartInfo(windows ? "cmd.exe" : "/bin/sh") { UseShellExecute = false };
        startInfo.ArgumentList.Add(windows ? "/c" : "-c");
        startInfo.ArgumentList.Add(windows ? "ping -n 30 127.0.0.1 > nul" : "sleep 30");
        return Process.Start(startInfo) ?? throw new InvalidOperationException("Failed to start test worker.");
    }

    private sealed class ReplacementBackend(CancellationTokenSource callerCancellation) : IWorkerIsolationBackend
    {
        public List<WorkerProcess> Launched { get; } = [];

        public bool IsSupported(IsolationProfile profile) => true;

        public ValueTask<WorkerProcess> LaunchAsync(
            WorkerLaunchRequest request,
            IsolationProfile profile,
            CancellationToken cancellationToken = default)
        {
            // The first worker cancels the caller when the replacement disposes it.
            var worker = new WorkerProcess(StartLongRunningProcess(), TimeSpan.FromMinutes(1),
                _ => new WorkerResourceUsage(TimeSpan.Zero, 1, 1), null, null, null,
                Launched.Count == 0 ? new CancelOnDispose(callerCancellation) : null);
            Launched.Add(worker);
            return ValueTask.FromResult(worker);
        }
    }

    private sealed class CancelOnDispose(CancellationTokenSource cancellation) : IDisposable
    {
        public void Dispose() => cancellation.Cancel();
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
            LaunchedProcess = new WorkerProcess(
                StartLongRunningProcess(),
                TimeSpan.FromMinutes(1),
                _ => new WorkerResourceUsage(TimeSpan.Zero, 1, 1));
            callerCancellation.Cancel();
            return ValueTask.FromResult(LaunchedProcess);
        }
    }
}
