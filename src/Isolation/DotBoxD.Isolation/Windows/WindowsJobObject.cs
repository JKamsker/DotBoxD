using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace DotBoxD.Isolation;

internal sealed class WindowsJobObject : IDisposable
{
    private const uint JobObjectBasicAndIoAccountingInformation = 1;
    private readonly WindowsNative.SafeWin32Handle _handle;
    private int _disposed;

    private WindowsJobObject(WindowsNative.SafeWin32Handle handle) => _handle = handle;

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

        var information = new WindowsNative.JobObjectExtendedLimitInformation
        {
            basicLimitInformation = new WindowsNative.JobObjectBasicLimitInformation
            {
                limitFlags = WindowsNative.JobObjectLimitKillOnJobClose |
                    WindowsNative.JobObjectLimitActiveProcess |
                    WindowsNative.JobObjectLimitProcessMemory |
                    WindowsNative.JobObjectLimitJobTime,
                activeProcessLimit = (uint)profile.MaxProcesses,
                perJobUserTimeLimit = profile.EffectiveMaxCpuTime.Ticks
            },
            jobMemoryLimit = UIntPtr.Zero,
            processMemoryLimit = new UIntPtr((ulong)profile.MaxMemoryBytes)
        };
        if (!WindowsNative.SetInformationJobObject(
                handle,
                WindowsNative.JobObjectExtendedLimitInformationClass,
                ref information,
                (uint)Marshal.SizeOf<WindowsNative.JobObjectExtendedLimitInformation>()))
        {
            var error = Marshal.GetLastWin32Error();
            handle.Dispose();
            throw new Win32Exception(error, "Unable to configure the worker Job Object.");
        }

        return new WindowsJobObject(handle);
    }

    public void Assign(IntPtr process)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        if (!WindowsNative.AssignProcessToJobObject(_handle, process))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Unable to assign the worker to its Job Object.");
        }
    }

    public WorkerResourceUsage? Sample(Process process)
    {
        ArgumentNullException.ThrowIfNull(process);
        if (Volatile.Read(ref _disposed) != 0 || process.HasExited)
        {
            return null;
        }

        var size = Marshal.SizeOf<WindowsNative.JobObjectBasicAndIoAccountingInformation>();
        var buffer = Marshal.AllocHGlobal(size);
        try
        {
            if (!WindowsNative.QueryInformationJobObject(
                    _handle,
                    JobObjectBasicAndIoAccountingInformation,
                    buffer,
                    (uint)size,
                    out _))
            {
                return null;
            }

            var accounting = Marshal.PtrToStructure<WindowsNative.JobObjectBasicAndIoAccountingInformation>(buffer);
            var cpuTicks = accounting.basicInfo.totalUserTime + accounting.basicInfo.totalKernelTime;
            return new WorkerResourceUsage(
                TimeSpan.FromTicks(cpuTicks),
                process.WorkingSet64,
                checked((int)accounting.basicInfo.activeProcesses));
        }
        catch (InvalidOperationException)
        {
            return null;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            _handle.Dispose();
        }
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
