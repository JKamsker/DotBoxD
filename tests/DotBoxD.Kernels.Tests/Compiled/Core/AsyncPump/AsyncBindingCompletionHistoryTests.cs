namespace DotBoxD.Kernels.Tests.Compiled.Core;

public sealed class AsyncBindingCompletionHistoryTests
{
    [Fact]
    public void Starts_on_the_worker_and_moves_inline_after_enough_synchronous_runs()
    {
        var history = new AsyncBindingCompletionHistory();

        for (var i = 0; i < AsyncBindingCompletionHistory.InitialSynchronousRuns; i++)
        {
            Assert.False(history.PrefersInline);
            history.Record(waited: false);
        }

        Assert.True(history.PrefersInline);
    }

    [Fact]
    public void A_wait_on_the_worker_restarts_the_count_without_growing_it()
    {
        var history = new AsyncBindingCompletionHistory();
        RecordSynchronous(history, AsyncBindingCompletionHistory.InitialSynchronousRuns - 1);

        history.Record(waited: true);
        RecordSynchronous(history, AsyncBindingCompletionHistory.InitialSynchronousRuns - 1);
        Assert.False(history.PrefersInline);

        history.Record(waited: false);
        Assert.True(history.PrefersInline);
    }

    [Fact]
    public void Each_wait_after_moving_inline_doubles_the_synchronous_runs_needed_to_retry()
    {
        var history = new AsyncBindingCompletionHistory();
        var required = AsyncBindingCompletionHistory.InitialSynchronousRuns;
        RecordSynchronous(history, required);

        for (var round = 0; round < 3; round++)
        {
            history.Record(waited: true);
            required *= 2;
            RecordSynchronous(history, required - 1);
            Assert.False(history.PrefersInline);
            history.Record(waited: false);
            Assert.True(history.PrefersInline);
        }
    }

    [Fact]
    public void Retry_window_is_capped()
    {
        var history = new AsyncBindingCompletionHistory();
        RecordSynchronous(history, AsyncBindingCompletionHistory.InitialSynchronousRuns);
        for (var round = 0; round < 32; round++)
        {
            history.Record(waited: true);
            RecordSynchronous(history, AsyncBindingCompletionHistory.MaxSynchronousRunsBeforeRetry);
            Assert.True(history.PrefersInline);
        }
    }

    private static void RecordSynchronous(AsyncBindingCompletionHistory history, int runs)
    {
        for (var i = 0; i < runs; i++)
        {
            history.Record(waited: false);
        }
    }
}
