using System.Diagnostics;
using DotBoxD.Isolation;

namespace DotBoxD.Kernels.Tests.Isolation;

public sealed class WorkerProcessUsageDisposalSurpriseTests
{
    [Fact]
    public async Task GetUsageReturnsNullWhenDisposalCompletesDuringMeasurement()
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

        await worker.DisposeAsync();
        releaseCallback.SetResult();

        Assert.Null(await sample);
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
