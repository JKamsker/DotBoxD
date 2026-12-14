using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace DotBoxD.Isolation;

internal static class WindowsNative
{
    internal const int ErrorAlreadyExists = 183;
    internal const int ErrorSuccess = 0;

    internal const uint CreateNoWindow = 0x08000000;
    internal const uint CreateUnicodeEnvironment = 0x00000400;
    internal const uint ExtendedStartupInfoPresent = 0x00080000;

    internal static readonly IntPtr ProcThreadAttributeHandleList = new(0x00020002);
    internal static readonly IntPtr ProcThreadAttributeSecurityCapabilities = new(0x00020009);

    internal const uint JobObjectExtendedLimitInformationClass = 9;
    internal const uint JobObjectLimitKillOnJobClose = 0x00002000;
    internal const uint JobObjectLimitActiveProcess = 0x00000008;
    internal const uint JobObjectLimitProcessMemory = 0x00000100;
    internal const uint JobObjectLimitJobTime = 0x00000004;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool CreateProcessW(
        string? applicationName,
        [In, Out] System.Text.StringBuilder commandLine,
        IntPtr processAttributes,
        IntPtr threadAttributes,
        [MarshalAs(UnmanagedType.Bool)] bool inheritHandles,
        uint creationFlags,
        IntPtr environment,
        string? currentDirectory,
        ref StartupInfoEx startupInfo,
        out ProcessInformation processInformation);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool InitializeProcThreadAttributeList(
        IntPtr attributeList,
        int attributeCount,
        int flags,
        ref IntPtr size);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool UpdateProcThreadAttribute(
        IntPtr attributeList,
        uint flags,
        IntPtr attribute,
        IntPtr value,
        IntPtr size,
        IntPtr previousValue,
        IntPtr returnSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern void DeleteProcThreadAttributeList(IntPtr attributeList);

    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern SafeWin32Handle CreateJobObjectW(IntPtr jobAttributes, string? name);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool SetInformationJobObject(
        SafeWin32Handle job,
        uint informationClass,
        ref JobObjectExtendedLimitInformation information,
        uint informationLength);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool AssignProcessToJobObject(SafeWin32Handle job, IntPtr process);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool TerminateProcess(IntPtr process, uint exitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetExitCodeProcess(IntPtr process, out uint exitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool QueryInformationJobObject(
        SafeWin32Handle job,
        uint informationClass,
        IntPtr information,
        uint informationLength,
        out uint returnLength);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool CloseHandle(IntPtr handle);

    [DllImport("userenv.dll", CharSet = CharSet.Unicode)]
    internal static extern int CreateAppContainerProfile(
        string appContainerName,
        string displayName,
        string description,
        IntPtr capabilities,
        uint capabilityCount,
        out IntPtr packageSid);

    [DllImport("userenv.dll", CharSet = CharSet.Unicode)]
    internal static extern int DeriveAppContainerSidFromAppContainerName(
        string appContainerName,
        out IntPtr packageSid);

    [DllImport("userenv.dll", CharSet = CharSet.Unicode)]
    internal static extern int DeleteAppContainerProfile(string appContainerName);

    [DllImport("userenv.dll", CharSet = CharSet.Unicode)]
    internal static extern int GetAppContainerFolderPath(string appContainerSid, out IntPtr path);

    [DllImport("userenv.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool CreateEnvironmentBlock(out IntPtr environment, IntPtr token, [MarshalAs(UnmanagedType.Bool)] bool inherit);

    [DllImport("userenv.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool DestroyEnvironmentBlock(IntPtr environment);

    [DllImport("advapi32.dll")]
    internal static extern IntPtr FreeSid(IntPtr packageSid);

    [DllImport("advapi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool IsValidSid(IntPtr sid);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct StartupInfo
    {
        internal int cb;
        internal IntPtr reserved;
        internal IntPtr desktop;
        internal IntPtr title;
        internal int x;
        internal int y;
        internal int xSize;
        internal int ySize;
        internal int xCountChars;
        internal int yCountChars;
        internal int fillAttribute;
        internal uint flags;
        internal ushort showWindow;
        internal ushort reserved2;
        internal IntPtr reserved2Data;
        internal IntPtr standardInput;
        internal IntPtr standardOutput;
        internal IntPtr standardError;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct StartupInfoEx
    {
        internal StartupInfo startupInfo;
        internal IntPtr attributeList;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct ProcessInformation
    {
        internal IntPtr process;
        internal IntPtr thread;
        internal int processId;
        internal int threadId;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct SecurityCapabilities
    {
        internal IntPtr appContainerSid;
        internal IntPtr capabilities;
        internal int capabilityCount;
        internal int reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct JobObjectExtendedLimitInformation
    {
        internal JobObjectBasicLimitInformation basicLimitInformation;
        internal IoCounters ioInfo;
        internal UIntPtr processMemoryLimit;
        internal UIntPtr jobMemoryLimit;
        internal UIntPtr peakProcessMemoryUsed;
        internal UIntPtr peakJobMemoryUsed;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct JobObjectBasicLimitInformation
    {
        internal long perProcessUserTimeLimit;
        internal long perJobUserTimeLimit;
        internal uint limitFlags;
        internal UIntPtr minimumWorkingSetSize;
        internal UIntPtr maximumWorkingSetSize;
        internal uint activeProcessLimit;
        internal UIntPtr affinity;
        internal uint priorityClass;
        internal uint schedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct IoCounters
    {
        internal ulong readOperationCount;
        internal ulong writeOperationCount;
        internal ulong otherOperationCount;
        internal ulong readTransferCount;
        internal ulong writeTransferCount;
        internal ulong otherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct JobObjectBasicAndIoAccountingInformation
    {
        internal JobObjectBasicAccountingInformation basicInfo;
        internal IoCounters ioInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct JobObjectBasicAccountingInformation
    {
        internal long totalUserTime;
        internal long totalKernelTime;
        internal long thisPeriodTotalUserTime;
        internal long thisPeriodTotalKernelTime;
        internal uint totalPageFaultCount;
        internal uint totalProcesses;
        internal uint activeProcesses;
        internal uint totalTerminatedProcesses;
    }

    internal sealed class SafeWin32Handle : SafeHandleZeroOrMinusOneIsInvalid
    {
        internal SafeWin32Handle() : base(ownsHandle: true)
        {
        }

        internal static SafeWin32Handle Own(IntPtr value)
        {
            var safeHandle = new SafeWin32Handle();
            safeHandle.SetHandle(value);
            return safeHandle;
        }

        protected override bool ReleaseHandle() => CloseHandle(handle);
    }
}
