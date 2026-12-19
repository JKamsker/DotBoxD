using System.Diagnostics;
using DotBoxD.Isolation;

namespace DotBoxD.Kernels.Tests.Isolation;

// System.Diagnostics.Process records "has exited" one statement before it records the exit code. When several
// threads asked a worker about its exit at once (a waiter, the supervisor's own wait, a kill checking HasExited),
// one of them could read exit code 0 for a worker that failed or was killed.
public sealed class WorkerExitCodeTests
{
    [Fact]
    public async Task Every_observer_of_a_failing_worker_sees_its_real_exit_code()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        for (var attempt = 0; attempt < 60; attempt++)
        {
            var process = Process.Start(new ProcessStartInfo("/bin/sh")
            {
                ArgumentList = { "-c", "exit 42" },
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false
            })!;
            await using var worker = new WorkerProcess(process, TimeSpan.FromSeconds(30));
            using var stop = new CancellationTokenSource();
            var prober = Task.Run(() =>
            {
                while (!stop.IsCancellationRequested)
                {
                    _ = worker.HasExited;
                    _ = worker.GetUsage();
                }
            });
            var waiters = Enumerable.Range(0, 6).Select(_ => Task.Run(() => worker.WaitForExitAsync().AsTask())).ToArray();

            var codes = await Task.WhenAll(waiters).WaitAsync(TimeSpan.FromSeconds(30));
            await stop.CancelAsync();
            await prober;

            Assert.All(codes, code => Assert.Equal(42, code));
            Assert.True(worker.HasExited);
        }
    }

    [Fact]
    public async Task A_killed_worker_is_never_reported_as_exiting_cleanly()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        for (var attempt = 0; attempt < 40; attempt++)
        {
            var process = Process.Start(new ProcessStartInfo("/bin/sh")
            {
                ArgumentList = { "-c", "read line" },
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false
            })!;
            await using var worker = new WorkerProcess(process, TimeSpan.FromSeconds(30));
            var exited = worker.WaitForExitAsync().AsTask();
            var second = Task.Run(() => worker.WaitForExitAsync().AsTask());

            await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(worker.KillTree)));

            Assert.NotEqual(0, await exited.WaitAsync(TimeSpan.FromSeconds(30)));
            Assert.NotEqual(0, await second.WaitAsync(TimeSpan.FromSeconds(30)));
        }
    }
}
