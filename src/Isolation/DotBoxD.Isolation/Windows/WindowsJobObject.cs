using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace DotBoxD.Isolation;

/// <summary>
/// Job Object that bounds process count, committed memory, UI access and total CPU time. The
/// kernel enforces the user-mode limit; a watchdog adds kernel-mode time and terminates the job
/// once user plus kernel time reaches the limit.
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

    public static WindowsJobObject Create(IsolationProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ValidateLimits(profile);
        var handle = WindowsNative.CreateJobObjectW(IntPtr.Zero, null);
        if (handle.IsInvalid)
        {
            handle.Dispose();
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Unable to create the worker Job Object.");
        }

        try
        {
            var information = new WindowsNative.JobObjectExtendedLimitInformation
            {
                basicLimitInformation = new WindowsNative.JobObjectBasicLimitInformation
                {
                    limitFlags = WindowsNative.JobObjectLimitKillOnJobClose |
                        WindowsNative.JobObjectLimitActiveProcess |
                        WindowsNative.JobObjectLimitJobMemory |
                        WindowsNative.JobObjectLimitJobTime,
                    activeProcessLimit = (uint)profile.MaxProcesses,
                    perJobUserTimeLimit = profile.EffectiveMaxCpuTime.Ticks
                },
                jobMemoryLimit = new UIntPtr((ulong)profile.MaxMemoryBytes)
            };
            if (!WindowsNative.SetInformationJobObject(
                    handle,
                    WindowsNative.JobObjectExtendedLimitInformationClass,
                    ref information,
                    (uint)Marshal.SizeOf<WindowsNative.JobObjectExtendedLimitInformation>()))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Unable to configure the worker Job Object.");
            }

            var uiRestrictions = WindowsNative.JobObjectUiLimitAll;
            if (!WindowsNative.SetInformationJobObject(
                    handle, WindowsNative.JobObjectBasicUiRestrictionsClass, ref uiRestrictions, sizeof(uint)))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Unable to apply the worker UI restrictions.");
            }

            return new WindowsJobObject(handle, profile.EffectiveMaxCpuTime);
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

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

    private static void ValidateLimits(IsolationProfile profile)
    {
        var maxRepresentableMemory = UIntPtr.Size == sizeof(uint) ? uint.MaxValue : ulong.MaxValue;
        if (profile.MaxMemoryBytes < 1 || profile.MaxProcesses < 1 ||
            profile.EffectiveMaxCpuTime <= TimeSpan.Zero ||
            (ulong)profile.MaxMemoryBytes > maxRepresentableMemory)
        {
            throw new ArgumentOutOfRangeException(nameof(profile), "Worker limits must be positive and representable by Windows Job Objects.");
        }
    }
}
