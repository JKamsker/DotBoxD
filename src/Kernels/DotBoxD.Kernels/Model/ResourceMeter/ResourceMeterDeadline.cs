using System.Diagnostics;
using DotBoxD.Kernels.Sandbox;

namespace DotBoxD.Kernels.Model;

/// <summary>
/// A run's absolute wall-time deadline. The deadline is decided by the high-resolution clock
/// (<see cref="Stopwatch"/>), but most checks only read the much cheaper low-resolution tick count
/// (<see cref="Environment.TickCount64"/>, ~6 ns vs ~23 ns per read): while that coarse clock shows the deadline is
/// still more than <see cref="CoarseMarginMs"/> away, the deadline cannot have passed, so no precise read is
/// needed. Every precise read re-anchors the coarse window, and a window never spans more than
/// <see cref="MaxCoarseWindowMs"/>, so drift between the two clocks cannot accumulate. Within the margin before
/// the deadline every check reads the precise clock, so the deadline is enforced exactly as before: never early,
/// and not later than the next check after it passes.
/// </summary>
internal struct ResourceMeterDeadline
{
    // Must exceed the coarse clock's resolution (typically 1-4 ms on Linux, ~15.6 ms on Windows) plus any skew.
    internal const long CoarseMarginMs = 32;
    internal const long MaxCoarseWindowMs = 250;

    private long _deadline;
    private long _coarseCheckAfter;

    public static ResourceMeterDeadline Create(ResourceLimits limits)
    {
        var now = Stopwatch.GetTimestamp();
        var timeoutTicks = Math.Ceiling(limits.EffectiveWallTime.TotalSeconds * Stopwatch.Frequency);
        var cappedTicks = timeoutTicks >= long.MaxValue - now
            ? long.MaxValue - now
            : (long)timeoutTicks;
        var deadline = new ResourceMeterDeadline { _deadline = now + Math.Max(1, cappedTicks) };
        deadline.Anchor(now);
        return deadline;
    }

    public void ThrowIfElapsed()
    {
        if (Environment.TickCount64 < Volatile.Read(ref _coarseCheckAfter))
        {
            return;
        }

        var now = Stopwatch.GetTimestamp();
        if (now >= _deadline)
        {
            throw Elapsed();
        }

        Anchor(now);
    }

    public readonly TimeSpan RemainingWallTime()
    {
        var stopwatchTicks = _deadline - Stopwatch.GetTimestamp();
        if (stopwatchTicks <= 0)
        {
            throw Elapsed();
        }

        var timespanTicks = Math.Ceiling(stopwatchTicks / (double)Stopwatch.Frequency * TimeSpan.TicksPerSecond);
        if (timespanTicks >= TimeSpan.MaxValue.Ticks)
        {
            return TimeSpan.MaxValue;
        }

        return TimeSpan.FromTicks(Math.Max(1L, (long)timespanTicks));
    }

    // The coarse tick count is read after the precise timestamp, so it is not earlier than the moment `now`
    // describes; the window ends CoarseMarginMs before the deadline as measured from `now`.
    private void Anchor(long now)
    {
        var coarseNow = Environment.TickCount64;
        var remainingMs = (_deadline - now) / (double)Stopwatch.Frequency * 1000;
        var windowMs = Math.Min(remainingMs - CoarseMarginMs, MaxCoarseWindowMs);
        Volatile.Write(ref _coarseCheckAfter, windowMs <= 0 ? long.MinValue : coarseNow + (long)windowMs);
    }

    private static SandboxRuntimeException Elapsed()
        => new(new SandboxError(SandboxErrorCode.Timeout, "wall-time budget exhausted"));
}
