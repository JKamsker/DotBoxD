using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace DotBoxD.Isolation;

internal static class WindowsNative
{
    internal const int ErrorSuccess = 0;

    internal const uint DetachedProcess = 0x00000008;
    internal const uint CreateUnicodeEnvironment = 0x00000400;
    internal const uint ExtendedStartupInfoPresent = 0x00080000;
    internal const uint StartfUseStdHandles = 0x00000100;
    internal const uint CreateSuspended = 0x00000004;

    internal static readonly IntPtr ProcThreadAttributeHandleList = new(0x00020002);
    internal static readonly IntPtr ProcThreadAttributeSecurityCapabilities = new(0x00020009);
    internal static readonly IntPtr ProcThreadAttributeJobList = new(0x0002000D);
    internal static readonly IntPtr ProcThreadAttributeChildProcessPolicy = new(0x0002000E);
    internal static readonly IntPtr ProcThreadAttributeAllApplicationPackagesPolicy = new(0x0002000F);
    internal const int ProcessCreationChildProcessRestricted = 0x00000001;
    internal const int ProcessCreationAllApplicationPackagesOptOut = 0x00000001;
    internal const uint SeGroupEnabled = 0x00000004;
    internal const uint HandleFlagInherit = 0x00000001;

    internal const uint JobObjectBasicAccountingInformationClass = 1;
    internal const uint JobObjectBasicUiRestrictionsClass = 4;
    internal const uint JobObjectExtendedLimitInformationClass = 9;
    internal const uint JobObjectLimitKillOnJobClose = 0x00002000;
    internal const uint JobObjectLimitActiveProcess = 0x00000008;
    internal const uint JobObjectLimitJobMemory = 0x00000200;
    internal const uint JobObjectLimitJobTime = 0x00000004;
    internal const uint JobObjectLimitPriorityClass = 0x00000020;
    internal const uint BelowNormalPriorityClass = 0x00004000;
    internal const uint JobObjectCpuRateControlInformationClass = 15;
    internal const uint JobObjectCpuRateControlEnable = 0x00000001;
    internal const uint JobObjectCpuRateControlHardCap = 0x00000004;

    // DESKTOP, DISPLAYSETTINGS, EXITWINDOWS, GLOBALATOMS, HANDLES, READCLIPBOARD,
    // SYSTEMPARAMETERS and WRITECLIPBOARD.
    internal const uint JobObjectUiLimitAll = 0x000000FF;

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
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool SetHandleInformation(SafeHandle handle, uint mask, uint flags);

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
    internal static extern bool SetInformationJobObject(
        SafeWin32Handle job,
        uint informationClass,
        ref uint information,
        uint informationLength);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool SetInformationJobObject(
        SafeWin32Handle job,
        uint informationClass,
        ref JobObjectCpuRateControlInformation information,
        uint informationLength);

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
    internal static extern bool TerminateJobObject(SafeWin32Handle job, uint exitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern uint ResumeThread(IntPtr thread);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool TerminateProcess(IntPtr process, uint exitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetExitCodeProcess(SafeWin32Handle process, out uint exitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll")]
    internal static extern IntPtr LocalFree(IntPtr memory);

    [DllImport("userenv.dll", CharSet = CharSet.Unicode)]
    internal static extern int CreateAppContainerProfile(
        string appContainerName,
        string displayName,
        string description,
        IntPtr capabilities,
        uint capabilityCount,
        out IntPtr packageSid);

    [DllImport("userenv.dll", CharSet = CharSet.Unicode)]
    internal static extern int DeleteAppContainerProfile(string appContainerName);

    [DllImport("userenv.dll", CharSet = CharSet.Unicode)]
    internal static extern int DeriveAppContainerSidFromAppContainerName(string appContainerName, out IntPtr packageSid);

    [DllImport("userenv.dll", CharSet = CharSet.Unicode)]
    internal static extern int GetAppContainerFolderPath(string appContainerSid, out IntPtr path);

    [DllImport("kernelbase.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool DeriveCapabilitySidsFromName(
        string capabilityName,
        out IntPtr capabilityGroupSids,
        out uint capabilityGroupSidCount,
        out IntPtr capabilitySids,
        out uint capabilitySidCount);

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
    internal struct SidAndAttributes
    {
        internal IntPtr sid;
        internal uint attributes;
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

    /// <summary>JOBOBJECT_CPU_RATE_CONTROL_INFORMATION with the CpuRate member of its union.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct JobObjectCpuRateControlInformation
    {
        internal uint controlFlags;
        internal uint cpuRate;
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
