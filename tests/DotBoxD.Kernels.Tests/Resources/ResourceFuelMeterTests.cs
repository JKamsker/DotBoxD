using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Sandbox;

namespace DotBoxD.Kernels.Tests.Resources;

public sealed class ResourceFuelMeterTests
{
    [Fact]
    public void A_charge_past_the_limit_fails_and_still_counts()
    {
        var meter = Meter(maxFuel: 10);
        meter.ChargeFuel(10);

        AssertExhausted(() => meter.ChargeFuel(7));
        Assert.Equal(17, meter.FuelUsed);
        AssertExhausted(() => meter.ChargeFuel(0));
        Assert.Equal(17, meter.FuelUsed);
    }

    [Fact]
    public void A_charge_that_overflows_the_counter_fails_without_wrapping_it()
    {
        var meter = Meter(maxFuel: long.MaxValue);
        meter.ChargeFuel(long.MaxValue - 1);

        AssertExhausted(() => meter.ChargeFuel(2));
        Assert.Equal(long.MaxValue - 1, meter.FuelUsed);
    }

    [Fact]
    public void A_negative_charge_is_a_caller_error_and_charges_nothing()
    {
        var meter = Meter(maxFuel: 10);
        meter.ChargeFuel(4);

        Assert.Throws<ArgumentOutOfRangeException>(() => meter.ChargeFuel(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => meter.ChargeFuelUnits(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => meter.ChargeFuelUnits(0));
        Assert.Equal(4, meter.FuelUsed);
    }

    [Fact]
    public void Units_leave_the_meter_as_the_same_number_of_single_charges_would()
    {
        for (var maxFuel = 1; maxFuel <= 12; maxFuel++)
        {
            var single = Meter(maxFuel);
            var units = Meter(maxFuel);

            var singleError = Record.Exception(() => ChargeOneByOne(single, 9));
            var unitsError = Record.Exception(() => units.ChargeFuelUnits(9));

            Assert.Equal(singleError?.Message, unitsError?.Message);
            Assert.Equal(single.FuelUsed, units.FuelUsed);
        }
    }

    [Fact]
    public void Units_past_an_already_exceeded_limit_add_the_single_failing_charge()
    {
        var meter = Meter(maxFuel: 5);
        AssertExhausted(() => meter.ChargeFuel(8));

        AssertExhausted(() => meter.ChargeFuelUnits(3));
        Assert.Equal(9, meter.FuelUsed);
    }

    [Theory]
    [InlineData(1, 64)]
    [InlineData(9, 8)]
    [InlineData(64, 1)]
    [InlineData(100, 1)]
    public void Units_keep_the_deadline_cadence_of_single_charges(int units, int charges)
    {
        var meter = new ResourceMeter(new ResourceLimits(MaxFuel: long.MaxValue, MaxWallTime: TimeSpan.Zero));
        for (var i = 0; i < charges - 1; i++)
        {
            meter.ChargeFuelUnits(units);
        }

        var ex = Assert.Throws<SandboxRuntimeException>(() => meter.ChargeFuelUnits(units));
        Assert.Equal(SandboxErrorCode.Timeout, ex.Error.Code);
    }

    [Theory]
    [InlineData(9, 8, 56)]
    [InlineData(64, 1, 64)]
    [InlineData(100, 1, 28)]
    [InlineData(150, 1, 42)]
    public void Units_past_a_deadline_check_count_towards_the_next_one(int units, int charges, int untilNextCheck)
    {
        var meter = new ResourceMeter(
            new ResourceLimits(MaxFuel: long.MaxValue, MaxWallTime: TimeSpan.FromMilliseconds(500)));
        for (var i = 0; i < charges; i++)
        {
            meter.ChargeFuelUnits(units);
        }

        Thread.Sleep(550);
        ChargeOneByOne(meter, untilNextCheck - 1);

        var ex = Assert.Throws<SandboxRuntimeException>(() => meter.ChargeFuel(1));
        Assert.Equal(SandboxErrorCode.Timeout, ex.Error.Code);
    }

    [Fact]
    public void The_largest_charge_of_units_cannot_put_off_the_deadline_check()
    {
        var meter = new ResourceMeter(new ResourceLimits(MaxFuel: long.MaxValue, MaxWallTime: TimeSpan.Zero));
        meter.ChargeFuel(1);

        var ex = Assert.Throws<SandboxRuntimeException>(() => meter.ChargeFuelUnits(int.MaxValue));
        Assert.Equal(SandboxErrorCode.Timeout, ex.Error.Code);
    }

    [Fact]
    public void A_deadline_that_comes_due_before_the_fuel_runs_out_is_reported_first()
    {
        var meter = new ResourceMeter(new ResourceLimits(MaxFuel: 70, MaxWallTime: TimeSpan.Zero));

        var ex = Assert.Throws<SandboxRuntimeException>(() => meter.ChargeFuelUnits(80));
        Assert.Equal(SandboxErrorCode.Timeout, ex.Error.Code);
    }

    private static void ChargeOneByOne(ResourceMeter meter, int count)
    {
        for (var i = 0; i < count; i++)
        {
            meter.ChargeFuel(1);
        }
    }

    private static ResourceMeter Meter(long maxFuel) => new(new ResourceLimits(MaxFuel: maxFuel));

    private static void AssertExhausted(Action charge)
    {
        var ex = Assert.Throws<SandboxRuntimeException>(charge);
        Assert.Equal(SandboxErrorCode.QuotaExceeded, ex.Error.Code);
        Assert.Equal("fuel exhausted", ex.Error.SafeMessage);
    }
}
