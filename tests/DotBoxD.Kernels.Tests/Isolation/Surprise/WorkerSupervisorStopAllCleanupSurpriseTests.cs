using System.Diagnostics;
using System.Reflection;
using DotBoxD.Capabilities;
using DotBoxD.Isolation;

namespace DotBoxD.Kernels.Tests.Isolation.Surprise;

public sealed class WorkerSupervisorStopAllCleanupSurpriseTests
{
    [Fact]
    public async Task StopAllAttemptsEveryWorkerBeforeReportingCleanupFailure()
    {
        var firstFailure = new InvalidOperationException("first worker cleanup failed");
        var firstResource = new TrackingResource(firstFailure);
        var secondResource = new TrackingResource();
        var first = CreateWorker(firstResource);
        var second = CreateWorker(secondResource);
        var backend = new RecordingBackend(first, second);
        var supervisor = new WorkerSupervisor(backend);
        var profile = new IsolationProfile("test") { RequireAuthenticatedIpc = false };

        try
        {
            await supervisor.StartAsync(Request("first"), profile);
            await supervisor.StartAsync(Request("second"), profile);

            Assert.NotNull(supervisor.GetUsage("first"));
            Assert.NotNull(supervisor.GetUsage("second"));

            var failure = await Record.ExceptionAsync(() => supervisor.StopAllAsync().AsTask());

            Assert.Same(firstFailure, failure);
            Assert.True(firstResource.Disposed);
            Assert.True(secondResource.Disposed);
            Assert.Null(supervisor.GetUsage("first"));
            Assert.Null(supervisor.GetUsage("second"));
        }
        finally
        {
            await first.DisposeAsync();
            await second.DisposeAsync();
        }
    }

    private static WorkerLaunchRequest Request(string id)
        => new(new PluginIdentity(id, "1.0.0"), "/bin/true");

    private static WorkerProcess CreateWorker(TrackingResource resources)
    {
        var isWindows = OperatingSystem.IsWindows();
        var startInfo = new ProcessStartInfo
        {
            FileName = isWindows ? "cmd.exe" : "/bin/sh",
            UseShellExecute = false,
            CreateNoWindow = true
        };
        startInfo.ArgumentList.Add(isWindows ? "/c" : "-c");
        startInfo.ArgumentList.Add(isWindows ? "ping 127.0.0.1 -n 31 > nul" : "sleep 30");

        var process = Process.Start(startInfo)!;

        var constructor = typeof(WorkerProcess).GetConstructor(
            BindingFlags.Instance | BindingFlags.NonPublic,
            binder: null,
            [
                typeof(Process), typeof(TimeSpan), typeof(Func<Process, WorkerResourceUsage?>),
                typeof(Stream), typeof(Stream), typeof(Stream), typeof(IDisposable),
                typeof(Func<int>), typeof(Action), typeof(Action)
            ],
            modifiers: null)!;

        return (WorkerProcess)constructor.Invoke([
            process,
            TimeSpan.FromMinutes(1),
            (Func<Process, WorkerResourceUsage?>)(_ => new WorkerResourceUsage(TimeSpan.Zero, 1, 1)),
            null,
            null,
            null,
            resources,
            null,
            (Action)(() =>
            {
                if (!process.HasExited)
                    process.Kill(entireProcessTree: true);
            }),
            null
        ]);
    }

    private sealed class RecordingBackend(WorkerProcess first, WorkerProcess second) : IWorkerIsolationBackend
    {
        private readonly Queue<WorkerProcess> _workers = new([first, second]);

        public bool IsSupported(IsolationProfile profile) => true;

        public ValueTask<WorkerProcess> LaunchAsync(
            WorkerLaunchRequest request,
            IsolationProfile profile,
            CancellationToken cancellationToken = default)
            => ValueTask.FromResult(_workers.Dequeue());
    }

    private sealed class TrackingResource(Exception? failure = null) : IDisposable
    {
        private readonly Exception? _failure = failure;

        public bool Disposed { get; private set; }

        public void Dispose()
        {
            Disposed = true;
            if (_failure is not null)
                throw _failure;
        }
    }
}
