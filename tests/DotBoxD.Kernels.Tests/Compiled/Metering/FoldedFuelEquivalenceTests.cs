using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Sandbox;

namespace DotBoxD.Kernels.Tests.Compiled.Metering;

/// <summary>
/// Merging fuel charges must be invisible: for every budget a run can fail on, the merged kernel stops with the
/// same error, the same counters and the same host calls as the kernel that charges each IR node separately.
/// </summary>
public sealed class FoldedFuelEquivalenceTests
{
    [Fact]
    public async Task Every_fuel_budget_stops_at_the_same_point()
    {
        using var kernel = await FoldedFuelKernel.CreateAsync();
        var rows = FoldedFuelKernel.Rows(1, 2, 3, 40, 500, 6);
        var total = kernel.RunSeparate(Limits, rows).Usage.FuelUsed;
        Assert.InRange(total, 300, 5_000);

        for (var fuel = 1L; fuel <= total; fuel++)
        {
            var limits = Limits with { MaxFuel = fuel };
            Assert.Equal(kernel.RunSeparate(limits, rows), kernel.RunFolded(limits, rows));
        }
    }

    [Fact]
    public async Task Every_other_budget_stops_at_the_same_point()
    {
        using var kernel = await FoldedFuelKernel.CreateAsync();
        var rows = FoldedFuelKernel.Rows(1, 2, 3, 40);
        var usage = kernel.RunSeparate(Limits, rows).Usage;

        for (var bytes = 1L; bytes <= usage.AllocatedBytes; bytes++)
        {
            Compare(Limits with { MaxAllocatedBytes = bytes });
        }

        for (var calls = 0; calls <= usage.HostCalls; calls++)
        {
            Compare(Limits with { MaxHostCalls = calls });
        }

        for (var iterations = 0; iterations <= usage.LoopIterations; iterations++)
        {
            Compare(Limits with { MaxLoopIterations = iterations });
        }

        void Compare(ResourceLimits limits)
            => Assert.Equal(kernel.RunSeparate(limits, rows), kernel.RunFolded(limits, rows));
    }

    [Theory]
    [InlineData(1, int.MaxValue)]
    [InlineData(int.MaxValue / 4, 5)]
    public async Task Arithmetic_overflow_happens_after_the_same_charges(int first, int second)
    {
        using var kernel = await FoldedFuelKernel.CreateAsync();
        var rows = FoldedFuelKernel.Rows(first, second);

        var folded = kernel.RunFolded(Limits, rows);

        Assert.StartsWith(nameof(SandboxErrorCode.InvalidInput), folded.Result, StringComparison.Ordinal);
        Assert.Equal(kernel.RunSeparate(Limits, rows), folded);
    }

    [Fact]
    public async Task Merging_removes_charge_calls_from_the_emitted_code()
    {
        using var kernel = await FoldedFuelKernel.CreateAsync();

        var (folded, separate) = kernel.IlLength;

        Assert.True(folded < separate * 0.75, $"{folded} of {separate} IL bytes");
    }

    [Fact]
    public async Task The_merged_kernel_passes_the_verifier()
    {
        using var kernel = await FoldedFuelKernel.CreateAsync();
        var rows = FoldedFuelKernel.Rows(1, 2, 3, 40);

        var hosted = await kernel.RunHostedAsync(rows);

        Assert.True(hosted.Succeeded, hosted.Error?.SafeMessage);
        Assert.Equal(ExecutionMode.Compiled, hosted.ActualMode);
        Assert.Equal(kernel.RunFolded(Limits, rows).Result, FoldedFuelKernel.Render(hosted.Value!));
    }

    private static ResourceLimits Limits
        => new(MaxFuel: 1_000_000, MaxWallTime: TimeSpan.FromSeconds(30));
}
