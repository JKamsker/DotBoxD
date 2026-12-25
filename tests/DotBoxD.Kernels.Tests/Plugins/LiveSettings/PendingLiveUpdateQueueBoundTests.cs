using DotBoxD.Plugins.Runtime.Lifecycle;

namespace DotBoxD.Kernels.Tests.Plugins.LiveSettings;

/// <summary>
/// A kernel enqueues the same synchronizer on every event. While one run is slow, the queue may hold that run and a
/// single follow-up, which reads the state as it is when it starts and so covers every request made before that.
/// </summary>
public sealed class PendingLiveUpdateQueueBoundTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task Repeated_requests_behind_a_slow_update_share_one_follow_up_that_sees_the_latest_state()
    {
        var queue = new PendingLiveUpdateQueue();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        var state = 0;
        var committed = -1;
        var runs = 0;
        Action synchronize = () =>
        {
            var run = Interlocked.Increment(ref runs);
            var observed = Volatile.Read(ref state);
            if (run == 1)
            {
                started.SetResult();
                Assert.True(release.Wait(Timeout));
            }

            Volatile.Write(ref committed, observed);
        };

        try
        {
            queue.Enqueue(synchronize);
            await started.Task.WaitAsync(Timeout);
            for (var i = 1; i <= 1_000; i++)
            {
                Volatile.Write(ref state, i);
                queue.Enqueue(synchronize);
            }

            Assert.Equal(2, queue.PendingCount);
            Assert.Equal(1, Volatile.Read(ref runs));
        }
        finally
        {
            release.Set();
        }

        await queue.FlushAsync().AsTask().WaitAsync(Timeout);
        Assert.Equal(2, runs);
        Assert.Equal(1_000, committed);
        Assert.Equal(0, queue.PendingCount);

        // The lane is released with its last run: a later request starts a new one.
        Volatile.Write(ref state, 1_001);
        queue.Enqueue(synchronize);
        await queue.FlushAsync().AsTask().WaitAsync(Timeout);
        Assert.Equal(1_001, committed);
    }

    [Fact]
    public async Task Different_updates_do_not_wait_for_each_other()
    {
        var queue = new PendingLiveUpdateQueue();
        using var release = new ManualResetEventSlim();
        var otherRan = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            queue.Enqueue(() => release.Wait(Timeout));
            queue.Enqueue(() => otherRan.SetResult());
            await otherRan.Task.WaitAsync(Timeout);
        }
        finally
        {
            release.Set();
        }

        await queue.FlushAsync().AsTask().WaitAsync(Timeout);
    }

    [Fact]
    public async Task Follow_up_runs_after_a_failed_update_and_the_failure_is_still_reported()
    {
        var queue = new PendingLiveUpdateQueue();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        var failure = new InvalidOperationException("first run failed");
        var runs = 0;
        Action synchronize = () =>
        {
            if (Interlocked.Increment(ref runs) == 1)
            {
                started.SetResult();
                release.Wait(Timeout);
                throw failure;
            }
        };

        queue.Enqueue(synchronize);
        await started.Task.WaitAsync(Timeout);
        queue.Enqueue(synchronize);
        var flush = queue.FlushAsync().AsTask();
        release.Set();

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => flush.WaitAsync(Timeout));
        Assert.Same(failure, error.InnerException);
        Assert.Equal(2, runs);
        Assert.Equal(0, queue.PendingCount);
    }
}
