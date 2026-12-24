using DotBoxD.Hosting.Execution.Compiled;

namespace DotBoxD.Kernels.Tests.Execution;

// Compiled runs that may block on an async binding get a dedicated thread. Those threads are reused, but each
// run must still see its caller's ExecutionContext and nothing a previous run left behind.
public sealed class CompiledWorkerThreadsTests
{
    private static readonly AsyncLocal<string?> Ambient = new();

    [Fact]
    public async Task Finished_worker_threads_are_reused()
    {
        var threads = new HashSet<int>();
        for (var i = 0; i < 20; i++)
        {
            threads.Add(await RunAsync(() => Environment.CurrentManagedThreadId));
            await WaitForParkedWorkerAsync();
        }

        // Other tests may claim a parked thread in between; reuse must still happen at least once.
        Assert.True(threads.Count < 20, $"every run started a new thread ({threads.Count} threads)");
    }

    [Fact]
    public async Task Runs_use_a_dedicated_background_thread()
    {
        var (name, isBackground, isPoolThread) = await RunAsync(() =>
            (Thread.CurrentThread.Name, Thread.CurrentThread.IsBackground, Thread.CurrentThread.IsThreadPoolThread));

        Assert.Equal("DotBoxD compiled async worker", name);
        Assert.True(isBackground);
        Assert.False(isPoolThread);
    }

    [Fact]
    public async Task Runs_see_the_caller_context_and_not_a_previous_run()
    {
        Ambient.Value = "caller";
        var seen = await RunAsync(() =>
        {
            var value = Ambient.Value;
            Ambient.Value = "leaked";
            return value;
        });
        await WaitForParkedWorkerAsync();

        Ambient.Value = null;
        var next = await RunAsync(() => Ambient.Value);

        Assert.Equal("caller", seen);
        Assert.Null(next);
    }

    [Fact]
    public async Task Runs_without_flow_do_not_see_a_previous_run()
    {
        await RunWithoutFlowAsync(() =>
        {
            Ambient.Value = "leaked";
            return 0;
        });
        await WaitForParkedWorkerAsync();

        var next = await RunWithoutFlowAsync(() => Ambient.Value);

        Assert.Null(next);
    }

    private static Task<T> RunWithoutFlowAsync<T>(Func<T> work)
    {
        using (ExecutionContext.SuppressFlow())
        {
            return RunAsync(work);
        }
    }

    private static Task<T> RunAsync<T>(Func<T> work)
    {
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        CompiledWorkerThreads.Run(() =>
        {
            try
            {
                completion.SetResult(work());
            }
            catch (Exception ex)
            {
                completion.SetException(ex);
            }
        });
        return completion.Task;
    }

    private static async Task WaitForParkedWorkerAsync()
    {
        for (var i = 0; i < 500 && CompiledWorkerThreads.IdleCount == 0; i++)
        {
            await Task.Delay(10);
        }
    }
}
