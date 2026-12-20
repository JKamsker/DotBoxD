using System.ComponentModel;

namespace DotBoxD.Isolation;

/// <summary>The JOBOBJECT_EXTENDED_LIMIT_INFORMATION fields a worker's Job Object sets.</summary>
internal readonly record struct WindowsJobExtendedLimits(
    uint LimitFlags,
    uint ActiveProcessLimit,
    uint PriorityClass,
    long PerJobUserTimeLimit,
    ulong JobMemoryLimit);

/// <summary>
/// The Job Object calls <see cref="WindowsJobLimits.Apply"/> makes, each returning 0 or a Win32 error code. The
/// native implementation calls SetInformationJobObject; tests substitute one that refuses some calls.
/// </summary>
internal interface IWindowsJobConfigurator
{
    int SetExtendedLimits(WindowsJobExtendedLimits limits);

    /// <summary>Applies a hard CPU rate cap in hundredths of a percent of all processors.</summary>
    int SetCpuRate(uint rate);

    int SetUiRestrictions(uint restrictions);
}

/// <summary>
/// The limits of one worker's Job Object and the order in which they are applied. Platform-neutral, so the
/// fallback for an account that may not set a priority class is tested on every OS.
/// </summary>
internal readonly record struct WindowsJobLimits(uint ActiveProcessLimit, long UserTimeTicks, ulong MemoryBytes, uint? CpuRate)
{
    internal const int ErrorPrivilegeNotHeld = 1314;

    /// <summary>Every limit flag except the priority class, which is the only one that may be dropped.</summary>
    internal const uint RequiredLimitFlags = WindowsNative.JobObjectLimitKillOnJobClose |
        WindowsNative.JobObjectLimitActiveProcess |
        WindowsNative.JobObjectLimitJobMemory |
        WindowsNative.JobObjectLimitJobTime;

    public static WindowsJobLimits For(IsolationProfile profile, int processors)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return new WindowsJobLimits(
            (uint)profile.MaxProcesses,
            profile.EffectiveMaxCpuTime.Ticks,
            (ulong)profile.MaxMemoryBytes,
            profile.MaxCpus is { } maxCpus ? CpuRateFor(maxCpus, processors) : null);
    }

    /// <summary>
    /// The Job Object rate for <paramref name="maxCpus"/> CPUs: hundredths of a percent of all
    /// <paramref name="processors"/> together, from 1 to 10000.
    /// </summary>
    internal static uint CpuRateFor(double maxCpus, int processors)
        => (uint)Math.Clamp(Math.Round(maxCpus / Math.Max(1, processors) * 10_000), 1, 10_000);

    /// <summary>
    /// Applies every limit, or throws. The below-normal priority class is a courtesy, not a boundary: where the
    /// account lacks SeIncreaseBasePriorityPrivilege (ERROR_PRIVILEGE_NOT_HELD) the whole extended limit block is
    /// set again without it, so the job still gets every other limit. Any other refusal, of either attempt or of a
    /// later call, throws; the caller then closes the job before any process was assigned to it.
    /// </summary>
    /// <returns>Whether the priority class was applied.</returns>
    public bool Apply(IWindowsJobConfigurator job)
    {
        ArgumentNullException.ThrowIfNull(job);
        var limits = new WindowsJobExtendedLimits(
            RequiredLimitFlags | WindowsNative.JobObjectLimitPriorityClass,
            ActiveProcessLimit,
            WindowsNative.BelowNormalPriorityClass,
            UserTimeTicks,
            MemoryBytes);
        var priorityClass = true;
        var error = job.SetExtendedLimits(limits);
        if (error == ErrorPrivilegeNotHeld)
        {
            priorityClass = false;
            error = job.SetExtendedLimits(limits with { LimitFlags = RequiredLimitFlags, PriorityClass = 0 });
        }

        ThrowIfFailed(error, "Unable to configure the worker Job Object.");
        if (CpuRate is { } rate)
        {
            ThrowIfFailed(job.SetCpuRate(rate), "Unable to apply the worker CPU rate limit.");
        }

        ThrowIfFailed(job.SetUiRestrictions(WindowsNative.JobObjectUiLimitAll), "Unable to apply the worker UI restrictions.");
        return priorityClass;
    }

    private static void ThrowIfFailed(int error, string message)
    {
        if (error != 0)
        {
            throw new Win32Exception(error, message);
        }
    }
}
