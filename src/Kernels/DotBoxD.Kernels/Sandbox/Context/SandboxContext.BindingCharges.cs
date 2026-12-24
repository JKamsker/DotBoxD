using System.Runtime.CompilerServices;
using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Model;

namespace DotBoxD.Kernels.Sandbox;

public sealed partial class SandboxContext : IDisposable
{
    internal bool CanBulkChargeLoopWork(long loopIterations, long fuel)
    {
        if (loopIterations < 0 || fuel < 0)
        {
            return false;
        }

        var budget = Budget;
        return loopIterations <= budget.Limits.MaxLoopIterations &&
               budget.LoopIterations <= budget.Limits.MaxLoopIterations - loopIterations &&
               budget.CanChargeFuel(fuel);
    }

    /// <summary>Charges as many consecutive one-unit fuel charges as given; see <see cref="ResourceFuelMeter"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void ChargeFuelUnits(int units)
    {
        CancellationToken.ThrowIfCancellationRequested();
        Budget.ChargeFuelUnits(units);
    }

    /// <summary>Charges the units, then <paramref name="amount"/>, as <see cref="ChargeFuel"/> would in turn.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void ChargeFuelUnitsAnd(int units, int amount)
    {
        CancellationToken.ThrowIfCancellationRequested();
        Budget.ChargeFuelUnitsAnd(units, amount);
    }

    internal bool CanBulkChargeFuel(long fuelPerUnit, long units)
    {
        if (fuelPerUnit < 0 || units < 0)
        {
            return false;
        }

        try
        {
            return Budget.CanChargeFuel(CheckedFuel(units, fuelPerUnit));
        }
        catch (SandboxRuntimeException)
        {
            return false;
        }
    }

    internal void ChargeBulkFuel(long fuelPerUnit, long units)
    {
        if (units == 0)
        {
            return;
        }

        if (!CanBulkChargeFuel(fuelPerUnit, units))
        {
            throw new SandboxRuntimeException(new SandboxError(
                SandboxErrorCode.QuotaExceeded,
                "fuel exhausted"));
        }

        ChargeFuel(CheckedFuel(units, fuelPerUnit));
    }

    internal bool CanBulkChargeValue(SandboxValue value, long count)
        => value is StringValue text && Budget.CanChargeStringValues(text.Value, count);

    internal void ChargeBulkValue(SandboxValue value, long count)
    {
        if (value is not StringValue text)
        {
            throw new SandboxRuntimeException(new SandboxError(
                SandboxErrorCode.ValidationError,
                "bulk value charging supports string literals only"));
        }

        CancellationToken.ThrowIfCancellationRequested();
        Budget.ChargeStringValues(text.Value, count);
    }

    internal bool CanBulkChargeBindingCalls(BindingDescriptor descriptor, long calls)
    {
        if (calls < 0 ||
            descriptor.IsAsync ||
            descriptor.RequiredCapability is not null ||
            descriptor.CostModel.MaxCallsPerRun is not null ||
            AllowedBindingIds is not null && !AllowedBindingIds.Contains(descriptor.Id) ||
            !Budget.CanChargeHostCalls(calls))
        {
            return false;
        }

        try
        {
            return Budget.CanChargeFuel(CheckedFuel(calls, descriptor.CostModel.BaseFuel));
        }
        catch (SandboxRuntimeException)
        {
            return false;
        }
    }

    internal void ChargeBindingCalls(BindingDescriptor descriptor, long calls)
    {
        if (calls == 0)
        {
            return;
        }

        if (!CanBulkChargeBindingCalls(descriptor, calls))
        {
            throw new SandboxRuntimeException(new SandboxError(
                SandboxErrorCode.QuotaExceeded,
                $"binding call budget exhausted at {descriptor.Id}"));
        }

        Budget.ChargeHostCalls(descriptor.Id, calls);
        ChargeFuel(CheckedFuel(calls, descriptor.CostModel.BaseFuel));
    }

    private static long CheckedFuel(long units, long fuelPerUnit)
    {
        try
        {
            return checked(units * fuelPerUnit);
        }
        catch (OverflowException)
        {
            throw new SandboxRuntimeException(new SandboxError(
                SandboxErrorCode.QuotaExceeded,
                "fuel exhausted"));
        }
    }
}
