using System.Diagnostics;
using DotBoxD.Isolation;

namespace DotBoxD.Kernels.Tests.Isolation;

public sealed class WorkerProcessUsageDisposalSurpriseTests
{
    [Fact]
    public async Task GetUsageReturnsNullWhenDisposalStartsDuringMeasurement()
    {
        var callbackEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseCallback = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var expected = new WorkerResourceUsage(TimeSpan.FromSeconds(1), 42, 1);
        var process = StartCompletedChildProcess();
        await using var worker = new WorkerProcess(
            process,
            TimeSpan.FromMinutes(1),
            _ =>
            {
                callbackEntered.SetResult();
                releaseCallback.Task.GetAwaiter().GetResult();
                return expected;
            });

        var sample = Task.Run(worker.GetUsage);
        await callbackEntered.Task;

        // Disposal waits for the measurement before it releases the process handle.
        var disposal = Task.Run(() => worker.DisposeAsync().AsTask());
        await WaitUntilDisposalStartedAsync(worker);
        releaseCallback.SetResult();

        Assert.Null(await sample);
        await disposal;
    }

    private static async Task WaitUntilDisposalStartedAsync(WorkerProcess worker)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (true)
        {
            timeout.Token.ThrowIfCancellationRequested();
            try
            {
                using var poll = new CancellationTokenSource(TimeSpan.FromMilliseconds(20));
                await worker.WaitForExitAsync(poll.Token);
            }
            catch (ObjectDisposedException)
            {
                return;
            }
            catch (OperationCanceledException)
            {
                // The measurement still holds the process gate, so the exit code is not available yet.
            }
        }
    }

    private static Process StartCompletedChildProcess()
    {
        var startInfo = OperatingSystem.IsWindows()
            ? new ProcessStartInfo("cmd.exe") { UseShellExecute = false }
            : new ProcessStartInfo("/bin/sh") { UseShellExecute = false };
        if (OperatingSystem.IsWindows())
        {
            startInfo.ArgumentList.Add("/c");
            startInfo.ArgumentList.Add("exit");
            startInfo.ArgumentList.Add("0");
        }
        else
        {
            startInfo.ArgumentList.Add("-c");
            startInfo.ArgumentList.Add("exit 0");
        }

        return Process.Start(startInfo)!;
    }
}
