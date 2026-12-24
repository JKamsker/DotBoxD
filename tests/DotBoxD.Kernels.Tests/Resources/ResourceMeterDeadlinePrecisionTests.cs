using System.Diagnostics;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Sandbox;

namespace DotBoxD.Kernels.Tests.Resources;

// Most deadline checks only read the coarse tick count; the precise clock still decides, so a deadline must never
// fire early and must fire at the first check after it passes, also across re-anchored coarse windows.
public sealed class ResourceMeterDeadlinePrecisionTests
{
    private static readonly TimeSpan Tolerance = TimeSpan.FromMilliseconds(50);

    [Theory]
    [InlineData(10, 0)]
    [InlineData(60, 0)]
    [InlineData(400, 0)]
    [InlineData(400, 7)]
    public void Deadline_fires_at_the_first_check_after_it_passes_and_never_before(int wallTimeMs, int checkEveryMs)
    {
        var wallTime = TimeSpan.FromMilliseconds(wallTimeMs);
        var sinceBeforeCreation = Stopwatch.StartNew();
        var meter = new ResourceMeter(new ResourceLimits(MaxFuel: long.MaxValue, MaxWallTime: wallTime));
        var sinceCreation = Stopwatch.StartNew();

        var error = Assert.Throws<SandboxRuntimeException>(() =>
        {
            while (sinceCreation.Elapsed < wallTime + TimeSpan.FromSeconds(5))
            {
                meter.CheckDeadline();
                if (checkEveryMs > 0)
                {
                    Thread.Sleep(checkEveryMs);
                }
            }
        });

        Assert.Equal(SandboxErrorCode.Timeout, error.Error.Code);
        Assert.True(sinceBeforeCreation.Elapsed >= wallTime, $"fired early after {sinceBeforeCreation.Elapsed}");
        Assert.True(
            sinceCreation.Elapsed <= wallTime + TimeSpan.FromMilliseconds(checkEveryMs) + Tolerance,
            $"fired late after {sinceCreation.Elapsed}");
    }

    [Fact]
    public void Remaining_wall_time_is_unaffected_by_coarse_checks()
    {
        var meter = new ResourceMeter(new ResourceLimits(MaxFuel: long.MaxValue, MaxWallTime: TimeSpan.FromHours(1)));

        for (var i = 0; i < 1_000; i++)
        {
            meter.CheckDeadline();
        }

        var remaining = meter.RemainingWallTime();
        Assert.InRange(remaining, TimeSpan.FromMinutes(59), TimeSpan.FromHours(1));
    }
}
