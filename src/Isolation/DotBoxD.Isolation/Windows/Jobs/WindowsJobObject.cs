using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace DotBoxD.Isolation;

/// <summary>
/// Job Object that bounds process count, committed memory, UI access, CPU rate and total CPU time. The
/// kernel enforces the user-mode time limit; a watchdog adds kernel-mode time and terminates the job
/// once user plus kernel time reaches the limit. Every process in the job also runs in the
/// below-normal priority class and cannot change it, unless the host account may not set a job's
/// priority class; the job then gets every other limit without it (<see cref="WindowsJobLimits.Apply"/>).
/// The class keeps an idle or ordinary worker out of the host's way but is not a bound: a thread may
/// still raise its own priority inside the class, so only <see cref="IsolationProfile.MaxCpus"/>
/// limits what a hostile worker can take.
/// </summary>
internal sealed class WindowsJobObject : IDisposable
{
    /// <summary>Exit code (STATUS_QUOTA_EXCEEDED) used when the CPU watchdog terminates the job.</summary>
    internal const uint CpuLimitExitCode = 0xC0000044;
    private static readonly TimeSpan MaxWatchdogInterval = TimeSpan.FromMilliseconds(100);
    private readonly WindowsNative.SafeWin32Handle _handle;
    private readonly long _cpuLimitTicks;
    private readonly Timer _watchdog;
    private int _disposed;

    private WindowsJobObject(WindowsNative.SafeWin32Handle handle, TimeSpan cpuLimit)
    {
        _handle = handle;
        _cpuLimitTicks = cpuLimit.Ticks;
        var interval = TimeSpan.FromTicks(Math.Clamp(cpuLimit.Ticks / 20, TimeSpan.TicksPerMillisecond * 10, MaxWatchdogInterval.Ticks));
        _watchdog = new Timer(static state => ((WindowsJobObject)state!).EnforceCpuLimit(), this, interval, interval);
    }

    public static WindowsJobObject Create(IsolationProfile profile) => Create(profile, static job => job);

    /// <summary>
    /// Creates the job, configuring it through <paramref name="intercept"/>'s wrapper around the native calls (tests
    /// use it to simulate refusals). Nothing is assigned to the job until it is fully configured: a failure closes
    /// it, which destroys it.
    /// </summary>
    internal static WindowsJobObject Create(
        IsolationProfile profile, Func<IWindowsJobConfigurator, IWindowsJobConfigurator> intercept)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(intercept);
        ValidateLimits(profile);
        var limits = WindowsJobLimits.For(profile, SystemProcessorCount());
        var handle = WindowsNative.CreateJobObjectW(IntPtr.Zero, null);
        if (handle.IsInvalid)
        {
            handle.Dispose();
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Unable to create the worker Job Object.");
        }

        try
        {
            var priorityClass = limits.Apply(intercept(new NativeConfigurator(handle)));
            return new WindowsJobObject(handle, profile.EffectiveMaxCpuTime) { PriorityClassApplied = priorityClass };
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    /// <summary>False when the account could not set the below-normal priority class and the job runs without it.</summary>
    internal bool PriorityClassApplied { get; private init; }

    public IntPtr Handle => _handle.DangerousGetHandle();

    public WorkerResourceUsage? Sample(Process process)
    {
        ArgumentNullException.ThrowIfNull(process);
        try
        {
            if (Volatile.Read(ref _disposed) != 0 || process.HasExited || !TryQuery(out var accounting))
            {
                return null;
            }

            return new WorkerResourceUsage(
                TimeSpan.FromTicks(accounting.totalUserTime + accounting.totalKernelTime),
                process.WorkingSet64,
                checked((int)accounting.activeProcesses));
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>Terminates every process in the job without waiting.</summary>
    public void Terminate()
    {
        try
        {
            if (Volatile.Read(ref _disposed) == 0)
            {
                WindowsNative.TerminateJobObject(_handle, 1);
            }
        }
        catch (ObjectDisposedException)
        {
            // Closing the job already killed the tree.
        }
    }

    /// <summary>Terminates every process in the job and waits briefly until none remain.</summary>
    public void TerminateAndWait(TimeSpan timeout)
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        try
        {
            WindowsNative.TerminateJobObject(_handle, 1);
        }
        catch (ObjectDisposedException)
        {
            return;
        }

        var deadline = Stopwatch.StartNew();
        while (deadline.Elapsed < timeout && TryQuery(out var accounting) && accounting.activeProcesses > 0)
        {
            Thread.Sleep(10);
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            _watchdog.Dispose();
            _handle.Dispose();
        }
    }

    private void EnforceCpuLimit()
    {
        try
        {
            if (Volatile.Read(ref _disposed) == 0 && TryQuery(out var accounting) &&
                accounting.totalUserTime + accounting.totalKernelTime >= _cpuLimitTicks)
            {
                WindowsNative.TerminateJobObject(_handle, CpuLimitExitCode);
            }
        }
        catch (ObjectDisposedException)
        {
            // The job closed concurrently; KILL_ON_JOB_CLOSE already ended the tree.
        }
    }

    private bool TryQuery(out WindowsNative.JobObjectBasicAccountingInformation accounting)
    {
        var size = Marshal.SizeOf<WindowsNative.JobObjectBasicAccountingInformation>();
        var buffer = Marshal.AllocHGlobal(size);
        try
        {
            if (WindowsNative.QueryInformationJobObject(
                    _handle, WindowsNative.JobObjectBasicAccountingInformationClass, buffer, (uint)size, out _))
            {
                accounting = Marshal.PtrToStructure<WindowsNative.JobObjectBasicAccountingInformation>(buffer);
                return true;
            }
        }
        catch (ObjectDisposedException)
        {
            // The job closed concurrently.
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }

        accounting = default;
        return false;
    }

    private const ushort AllProcessorGroups = 0xFFFF;

    // The rate is a share of the whole machine. Environment.ProcessorCount is what this process may use (its
    // affinity, its own job's cap, DOTNET_PROCESSOR_COUNT), which can be far fewer and would make the cap too loose.
    private static int SystemProcessorCount()
        => GetActiveProcessorCount(AllProcessorGroups) is var count and > 0 ? (int)count : Environment.ProcessorCount;

    [DllImport("kernel32.dll")]
    private static extern uint GetActiveProcessorCount(ushort groupNumber);

    private const uint CpuRateControlInformationClass = 15;
    private const uint CpuRateControlEnable = 0x00000001;
    private const uint CpuRateControlHardCap = 0x00000004;

    /// <summary>JOBOBJECT_CPU_RATE_CONTROL_INFORMATION with the CpuRate member of its union.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct CpuRateControlInformation
    {
        internal uint controlFlags;
        internal uint cpuRate;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetInformationJobObject(
        WindowsNative.SafeWin32Handle job, uint informationClass, ref CpuRateControlInformation information, uint informationLength);

    /// <summary>The real SetInformationJobObject calls on one job handle.</summary>
    private sealed class NativeConfigurator(WindowsNative.SafeWin32Handle handle) : IWindowsJobConfigurator
    {
        public int SetExtendedLimits(WindowsJobExtendedLimits limits)
        {
            var information = new WindowsNative.JobObjectExtendedLimitInformation
            {
                basicLimitInformation = new WindowsNative.JobObjectBasicLimitInformation
                {
                    limitFlags = limits.LimitFlags,
                    activeProcessLimit = limits.ActiveProcessLimit,
                    priorityClass = limits.PriorityClass,
                    perJobUserTimeLimit = limits.PerJobUserTimeLimit
                },
                jobMemoryLimit = new UIntPtr(limits.JobMemoryLimit)
            };
            return Result(WindowsNative.SetInformationJobObject(
                handle,
                WindowsNative.JobObjectExtendedLimitInformationClass,
                ref information,
                (uint)Marshal.SizeOf<WindowsNative.JobObjectExtendedLimitInformation>()));
        }

        public int SetCpuRate(uint rate)
        {
            var information = new CpuRateControlInformation
            {
                controlFlags = CpuRateControlEnable | CpuRateControlHardCap,
                cpuRate = rate
            };
            return Result(SetInformationJobObject(
                handle, CpuRateControlInformationClass, ref information, (uint)Marshal.SizeOf<CpuRateControlInformation>()));
        }

        public int SetUiRestrictions(uint restrictions)
            => Result(WindowsNative.SetInformationJobObject(
                handle, WindowsNative.JobObjectBasicUiRestrictionsClass, ref restrictions, sizeof(uint)));

        // A failed call always reports an error; ERROR_GEN_FAILURE stands in if it did not, so failure is never 0.
        private static int Result(bool succeeded)
        {
            if (succeeded)
            {
                return 0;
            }

            var error = Marshal.GetLastWin32Error();
            return error != 0 ? error : 31;
        }
    }

    private static void ValidateLimits(IsolationProfile profile)
    {
        if (profile.MaxCpus is { } cpus && (!double.IsFinite(cpus) || cpus <= 0 || cpus > 4096))
        {
            throw new ArgumentOutOfRangeException(nameof(profile), "MaxCpus must be a positive, finite CPU count.");
        }

        var maxRepresentableMemory = UIntPtr.Size == sizeof(uint) ? uint.MaxValue : ulong.MaxValue;
        if (profile.MaxMemoryBytes < 1 || profile.MaxProcesses < 1 ||
            profile.EffectiveMaxCpuTime <= TimeSpan.Zero ||
            (ulong)profile.MaxMemoryBytes > maxRepresentableMemory)
        {
            throw new ArgumentOutOfRangeException(nameof(profile), "Worker limits must be positive and representable by Windows Job Objects.");
        }
    }
}
