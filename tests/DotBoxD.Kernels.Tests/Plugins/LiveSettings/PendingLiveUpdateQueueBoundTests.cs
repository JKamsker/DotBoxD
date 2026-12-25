using DotBoxD.Kernels.PluginIpc.Server.Abstractions;
using DotBoxD.Kernels.Tests._TestSupport;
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
                Assert.True(release.Wait(TimeSpan.FromSeconds(30)));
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
            queue.Enqueue(() => release.Wait());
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
                Assert.True(release.Wait(TimeSpan.FromSeconds(30)));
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

    [Fact]
    public async Task Kernel_keeps_a_value_assigned_while_an_older_update_is_running()
    {
        var server = PluginAddendumTestPolicies.CreateServer();
        await server.InstallAsync(FireDamagePluginPackage.Create());
        server.Hooks.On<DamageEvent>().Use<FireDamageKernel>();
        var kernel = server.Kernels.Get<PausingFireDamageSettings>("fire-damage");
        kernel.UpdateMode = LiveUpdateMode.AsyncSet;
        kernel.Value.PauseNextRead();
        try
        {
            await PublishAsync();
            await kernel.Value.ReadStarted.WaitAsync(Timeout);
            kernel.Value.MinDamage = 300;
            for (var i = 0; i < 20; i++)
            {
                await PublishAsync();
            }
        }
        finally
        {
            kernel.Value.Resume();
        }

        await kernel.FlushUpdatesAsync().AsTask().WaitAsync(Timeout);

        // The paused run, one follow-up for all later events, and the flush itself.
        Assert.Equal(3, kernel.Value.Reads);
        Assert.Equal(300, kernel.Value.MinDamage);
        Assert.Equal(300, kernel.Kernel.Value.Get<int>("MinDamage"));

        Task PublishAsync() => server.Hooks.PublishAsync(new DamageEvent("fire", 1, "player-1")).AsTask();
    }
}

/// <summary>Pauses a read after it took the value, or a write before it stores it, as a descheduled thread would.</summary>
internal sealed class PausingFireDamageSettings
{
    private readonly TaskCompletionSource _readStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _resume = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _writeStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _pauseNextRead;
    private int _pauseNextWrite;
    private int _minDamage = 100;
    private int _reads;

    public Task ReadStarted => _readStarted.Task;

    public Task WriteStarted => _writeStarted.Task;

    public int Reads => Volatile.Read(ref _reads);

    [LiveSetting]
    public int MinDamage
    {
        get
        {
            Interlocked.Increment(ref _reads);
            var value = Volatile.Read(ref _minDamage);
            if (Interlocked.Exchange(ref _pauseNextRead, 0) == 1)
            {
                _readStarted.SetResult();
                Assert.True(_resume.Task.Wait(TimeSpan.FromSeconds(30)));
            }

            return value;
        }
        set
        {
            if (Interlocked.Exchange(ref _pauseNextWrite, 0) == 1)
            {
                _writeStarted.SetResult();
                Assert.True(_resume.Task.Wait(TimeSpan.FromSeconds(30)));
            }

            Volatile.Write(ref _minDamage, value);
        }
    }

    public void PauseNextRead() => Volatile.Write(ref _pauseNextRead, 1);

    public void PauseNextWrite() => Volatile.Write(ref _pauseNextWrite, 1);

    public void Resume() => _resume.TrySetResult();
}
