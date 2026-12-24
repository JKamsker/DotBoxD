using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using DotBoxD.Isolation;

namespace DotBoxD.Kernels.Tests.Isolation;

/// <summary>
/// How a worker's Job Object is configured, above all the fallback for an account without
/// SeIncreaseBasePriorityPrivilege. CI runners are elevated, so the refusal is simulated: on every OS against the
/// platform-neutral configuration, and on Windows against a real job whose native calls are intercepted.
/// </summary>
public sealed class WindowsJobLimitsTests
{
    private const int ErrorAccessDenied = 5;
    private const int ErrorPrivilegeNotHeld = 1314;
    private const uint KillOnJobClose = 0x00002000;
    private const uint ActiveProcess = 0x00000008;
    private const uint JobMemory = 0x00000200;
    private const uint JobTime = 0x00000004;
    private const uint PriorityClass = 0x00000020;
    private const uint BelowNormal = 0x00004000;
    private const uint AllUiRestrictions = 0x000000FF;
    private static readonly WindowsJobLimits Limits = new(4, TimeSpan.FromMinutes(2).Ticks, 256L * 1024 * 1024, 2500);

    [Fact]
    public void AnAccountThatMaySetThePriorityClassGetsItWithEveryOtherLimit()
    {
        var job = new RecordingJob();

        Assert.True(Limits.Apply(job));
        var limits = Assert.Single(job.ExtendedLimits);
        Assert.Equal(KillOnJobClose | ActiveProcess | JobMemory | JobTime | PriorityClass, limits.LimitFlags);
        Assert.Equal(BelowNormal, limits.PriorityClass);
        AssertEveryOtherLimit(limits);
        Assert.Equal([2500u], job.CpuRates);
        Assert.Equal([AllUiRestrictions], job.UiRestrictions);
    }

    [Fact]
    public void AnAccountWithoutThePrivilegeGetsEveryLimitButThePriorityClass()
    {
        var job = new RecordingJob { RefusePriorityClass = ErrorPrivilegeNotHeld };

        Assert.False(Limits.Apply(job));
        Assert.Equal(2, job.ExtendedLimits.Count);
        // The retry sets the whole block again, so nothing the refused call carried is lost.
        var applied = job.ExtendedLimits[1];
        Assert.Equal(KillOnJobClose | ActiveProcess | JobMemory | JobTime, applied.LimitFlags);
        Assert.Equal(0u, applied.PriorityClass);
        AssertEveryOtherLimit(applied);
        Assert.Equal(job.ExtendedLimits[0] with { LimitFlags = applied.LimitFlags, PriorityClass = 0 }, applied);
        Assert.Equal([2500u], job.CpuRates);
        Assert.Equal([AllUiRestrictions], job.UiRestrictions);
    }

    [Fact]
    public void AnyOtherRefusalOfTheLimitsFailsWithoutRetrying()
    {
        var job = new RecordingJob { RefusePriorityClass = ErrorAccessDenied };

        var error = Assert.Throws<Win32Exception>(() => Limits.Apply(job));
        Assert.Equal(ErrorAccessDenied, error.NativeErrorCode);
        Assert.Single(job.ExtendedLimits);
        Assert.Empty(job.CpuRates);
        Assert.Empty(job.UiRestrictions);
    }

    [Fact]
    public void ARefusedRetryFailsInsteadOfLeavingTheJobWithoutLimits()
    {
        var job = new RecordingJob { RefusePriorityClass = ErrorPrivilegeNotHeld, RefuseExtendedLimits = ErrorAccessDenied };

        Assert.Equal(ErrorAccessDenied, Assert.Throws<Win32Exception>(() => Limits.Apply(job)).NativeErrorCode);
        Assert.Equal(2, job.ExtendedLimits.Count);
        Assert.Empty(job.CpuRates);
    }

    [Fact]
    public void OnlyThePriorityClassMayFallBackNeverTheCpuRateOrUiLimits()
    {
        var rate = new RecordingJob { RefuseCpuRate = ErrorPrivilegeNotHeld };
        Assert.Equal(ErrorPrivilegeNotHeld, Assert.Throws<Win32Exception>(() => Limits.Apply(rate)).NativeErrorCode);
        Assert.Empty(rate.UiRestrictions);

        var ui = new RecordingJob { RefuseUiRestrictions = ErrorPrivilegeNotHeld };
        Assert.Equal(ErrorPrivilegeNotHeld, Assert.Throws<Win32Exception>(() => Limits.Apply(ui)).NativeErrorCode);
    }

    [Fact]
    public void LimitsComeFromTheProfile()
    {
        var profile = new IsolationProfile("limits", MaxMemoryBytes: 64L * 1024 * 1024, MaxProcesses: 3)
        {
            MaxCpuTime = TimeSpan.FromSeconds(30),
            MaxCpus = 2
        };

        Assert.Equal(new WindowsJobLimits(3, TimeSpan.FromSeconds(30).Ticks, 64UL * 1024 * 1024, 2500), WindowsJobLimits.For(profile, 8));
        var unbounded = WindowsJobLimits.For(profile with { MaxCpus = null }, 8);
        Assert.Null(unbounded.CpuRate);
        var job = new RecordingJob();
        unbounded.Apply(job);
        Assert.Empty(job.CpuRates);
    }

    [Theory]
    [InlineData(1.0, 4, 2500u)]
    [InlineData(0.5, 1, 5000u)]
    [InlineData(64.0, 8, 10000u)]
    [InlineData(0.0001, 64, 1u)]
    public void CpuRateIsAShareOfAllProcessors(double maxCpus, int processors, uint expected)
        => Assert.Equal(expected, WindowsJobLimits.CpuRateFor(maxCpus, processors));

    [WindowsFact]
    [SupportedOSPlatform("windows10.0.16299")]
    public void ARealJobRefusedThePriorityClassKeepsEveryOtherLimit()
    {
        var profile = new IsolationProfile("fallback", MaxMemoryBytes: 96L * 1024 * 1024, MaxProcesses: 3)
        {
            MaxCpuTime = TimeSpan.FromSeconds(40),
            MaxCpus = 1
        };
        using var job = WindowsJobObject.Create(profile, native => new RefusingJob(native));

        Assert.False(job.PriorityClassApplied);
        var limits = Query<WindowsNative.JobObjectExtendedLimitInformation>(job, 9);
        Assert.Equal(KillOnJobClose | ActiveProcess | JobMemory | JobTime, limits.basicLimitInformation.limitFlags);
        Assert.Equal(3u, limits.basicLimitInformation.activeProcessLimit);
        Assert.Equal(TimeSpan.FromSeconds(40).Ticks, limits.basicLimitInformation.perJobUserTimeLimit);
        Assert.Equal(96UL * 1024 * 1024, limits.jobMemoryLimit.ToUInt64());
        var rate = Query<ulong>(job, 15);
        Assert.Equal(0x5u, (uint)rate); // CPU_RATE_CONTROL_ENABLE | CPU_RATE_CONTROL_HARD_CAP
        Assert.InRange((uint)(rate >> 32), 1u, 10_000u);
        Assert.Equal(AllUiRestrictions, Query<uint>(job, 4));

        // Unintercepted, the job reports truthfully whether the account could set the class (CI runners can).
        using var unintercepted = WindowsJobObject.Create(profile);
        var basic = Query<WindowsNative.JobObjectExtendedLimitInformation>(unintercepted, 9).basicLimitInformation;
        Assert.Equal(unintercepted.PriorityClassApplied, (basic.limitFlags & PriorityClass) != 0);
        Assert.Equal(unintercepted.PriorityClassApplied ? BelowNormal : 0u, basic.priorityClass);
    }

    [WindowsFact]
    [SupportedOSPlatform("windows10.0.16299")]
    public void ARealJobWhoseCpuRateIsRefusedIsNotCreated()
    {
        var profile = new IsolationProfile("refused") { MaxCpus = 1 };

        var error = Assert.Throws<Win32Exception>(() => WindowsJobObject.Create(profile, native => new RefusingJob(native) { RefuseCpuRate = true }));
        Assert.Equal(ErrorAccessDenied, error.NativeErrorCode);
    }

    private static void AssertEveryOtherLimit(WindowsJobExtendedLimits limits)
    {
        Assert.Equal(KillOnJobClose | ActiveProcess | JobMemory | JobTime, limits.LimitFlags & ~PriorityClass);
        Assert.Equal(4u, limits.ActiveProcessLimit);
        Assert.Equal(TimeSpan.FromMinutes(2).Ticks, limits.PerJobUserTimeLimit);
        Assert.Equal(256UL * 1024 * 1024, limits.JobMemoryLimit);
    }

    [SupportedOSPlatform("windows")]
    private static T Query<T>(WindowsJobObject job, uint informationClass)
        where T : struct
    {
        var size = Marshal.SizeOf<T>();
        var buffer = Marshal.AllocHGlobal(size);
        try
        {
            Assert.True(QueryInformationJobObject(job.Handle, informationClass, buffer, (uint)size, out _), $"Win32 error {Marshal.GetLastWin32Error()}");
            return Marshal.PtrToStructure<T>(buffer);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryInformationJobObject(IntPtr job, uint informationClass, IntPtr information, uint length, out uint returned);

    /// <summary>Records every call and refuses the ones a test names, as an unprivileged account would.</summary>
    private sealed class RecordingJob : IWindowsJobConfigurator
    {
        public int RefusePriorityClass { get; init; }

        public int RefuseExtendedLimits { get; init; }

        public int RefuseCpuRate { get; init; }

        public int RefuseUiRestrictions { get; init; }

        public List<WindowsJobExtendedLimits> ExtendedLimits { get; } = [];

        public List<uint> CpuRates { get; } = [];

        public List<uint> UiRestrictions { get; } = [];

        public int SetExtendedLimits(WindowsJobExtendedLimits limits)
        {
            ExtendedLimits.Add(limits);
            return (limits.LimitFlags & PriorityClass) != 0 ? RefusePriorityClass : RefuseExtendedLimits;
        }

        public int SetCpuRate(uint rate)
        {
            CpuRates.Add(rate);
            return RefuseCpuRate;
        }

        public int SetUiRestrictions(uint restrictions)
        {
            UiRestrictions.Add(restrictions);
            return RefuseUiRestrictions;
        }
    }

    /// <summary>Passes calls to the real job but refuses the priority class (and, if asked, the CPU rate).</summary>
    private sealed class RefusingJob(IWindowsJobConfigurator native) : IWindowsJobConfigurator
    {
        public bool RefuseCpuRate { get; init; }

        public int SetExtendedLimits(WindowsJobExtendedLimits limits)
            => (limits.LimitFlags & PriorityClass) != 0 ? ErrorPrivilegeNotHeld : native.SetExtendedLimits(limits);

        public int SetCpuRate(uint rate) => RefuseCpuRate ? ErrorAccessDenied : native.SetCpuRate(rate);

        public int SetUiRestrictions(uint restrictions) => native.SetUiRestrictions(restrictions);
    }
}
