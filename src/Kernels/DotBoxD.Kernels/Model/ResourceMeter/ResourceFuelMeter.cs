using System.Runtime.CompilerServices;

namespace DotBoxD.Kernels.Model;

/// <summary>
/// A run's remaining fuel and the wall-time checks that ride on it. Fuel is charged several times per IR statement,
/// so a charge that stays in budget is one compare and one subtraction plus the deadline-cadence counter; a charge
/// that does not is refused here and turned into its error by the caller, out of line.
/// </summary>
internal struct ResourceFuelMeter
{
    private const uint DeadlineCheckInterval = 64;
    private const uint LoopDeadlineCheckInterval = 4096;

    // Negative once a refused charge has been booked: the charge that exceeds the budget still counts as used.
    private long _remaining;

    // Unsigned, so that the largest number of units one charge can make still brings the check due.
    private uint _chargesSinceDeadlineCheck;
    private ResourceMeterDeadline _deadline;

    public ResourceFuelMeter(ResourceLimits limits)
    {
        _remaining = limits.MaxFuel;
        _deadline = ResourceMeterDeadline.Create(limits);
    }

    public readonly long Used(ResourceLimits limits) => limits.MaxFuel - _remaining;

    public readonly bool CanCharge(long amount) => amount >= 0 && amount <= _remaining;

    public void CheckDeadline() => _deadline.ThrowIfElapsed();

    public readonly TimeSpan RemainingWallTime() => _deadline.RemainingWallTime();

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryCharge(long amount) => TryCharge(amount, DeadlineCheckInterval);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryChargeLoopIteration(long amount) => TryCharge(amount, LoopDeadlineCheckInterval);

    /// <summary>Makes <paramref name="units"/> consecutive charges of one, in one step.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryChargeUnits(int units)
    {
        if (units <= 0 || units > _remaining)
        {
            return false;
        }

        _remaining -= units;
        _chargesSinceDeadlineCheck += (uint)units;
        if (_chargesSinceDeadlineCheck >= DeadlineCheckInterval)
        {
            CheckDeadlineCadence(charges: (uint)units);
        }

        return true;
    }

    /// <summary>
    /// Books refused units the way the single charges would have gone: those that still fit are charged (with the
    /// deadline check they may bring due), and the next one is the charge that exceeds the budget.
    /// </summary>
    public Exception RejectUnits(int units, ResourceLimits limits)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(units);
        var affordable = Math.Max(0, _remaining);
        _remaining -= affordable;
        if (_chargesSinceDeadlineCheck + affordable >= DeadlineCheckInterval)
        {
            CheckDeadlineCadence(charges: 1);
        }

        return Reject(1, limits);
    }

    /// <summary>Books a charge that was refused and returns its error.</summary>
    public Exception Reject(long amount, ResourceLimits limits)
    {
        if (amount < 0)
        {
            return new ArgumentOutOfRangeException(nameof(amount));
        }

        var used = ResourceMeterMath.AddNonNegativeChecked(Used(limits), amount, "fuel exhausted");
        _remaining = limits.MaxFuel - used;
        return ResourceMeterMath.Quota("fuel exhausted");
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool TryCharge(long amount, uint deadlineCheckInterval)
    {
        if (!CanCharge(amount))
        {
            return false;
        }

        _remaining -= amount;
        if (++_chargesSinceDeadlineCheck >= deadlineCheckInterval)
        {
            CheckDeadlineCadence(charges: 1);
        }

        return true;
    }

    // The last of the charges since the previous check may have been made in one step. Those after the one that brought
    // the check due count towards the next check, as they would have if made one by one.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void CheckDeadlineCadence(uint charges)
    {
        var afterCheck = Math.Min(_chargesSinceDeadlineCheck - DeadlineCheckInterval, charges - 1);
        _chargesSinceDeadlineCheck = afterCheck % DeadlineCheckInterval;
        _deadline.ThrowIfElapsed();
    }
}
