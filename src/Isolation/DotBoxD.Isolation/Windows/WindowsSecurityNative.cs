using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace DotBoxD.Isolation;

/// <summary>File-handle, security-descriptor and desktop interop used by the AppContainer backend.</summary>
internal static class WindowsSecurityNative
{
    internal const uint ReadControl = 0x00020000;
    internal const uint WriteDac = 0x00040000;
    internal const uint FileReadAttributes = 0x00000080;
    internal const uint FileShareRead = 0x00000001;
    internal const uint FileShareWrite = 0x00000002;
    internal const uint OpenExisting = 3;
    internal const uint FileFlagBackupSemantics = 0x02000000;
    internal const uint FileFlagOpenReparsePoint = 0x00200000;
    internal const uint FileAttributeDirectory = 0x00000010;
    internal const uint FileAttributeReparsePoint = 0x00000400;
    internal const uint FileNameNormalized = 0x0;

    internal const int SeFileObject = 1;
    internal const uint DaclSecurityInformation = 0x00000004;
    internal const uint ProtectedDaclSecurityInformation = 0x80000000;
    internal const uint UnprotectedDaclSecurityInformation = 0x20000000;

    internal const uint DesktopReadObjects = 0x0001;
    internal const uint DesktopCreateWindow = 0x0002;
    internal const uint DesktopCreateMenu = 0x0004;
    internal const uint DesktopWriteObjects = 0x0080;
    internal const uint GenericAll = 0x10000000;
    internal const int UoiName = 2;
    internal const uint ProcessQueryLimitedInformation = 0x1000;
    internal const int ErrorInvalidParameter = 87;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern SafeFileHandle CreateFileW(
        string fileName,
        uint desiredAccess,
        uint shareMode,
        IntPtr securityAttributes,
        uint creationDisposition,
        uint flagsAndAttributes,
        IntPtr templateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetFileInformationByHandle(SafeFileHandle file, out ByHandleFileInformation information);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern uint GetFinalPathNameByHandleW(
        SafeFileHandle file,
        [Out] char[] path,
        uint pathLength,
        uint flags);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern uint GetLongPathNameW(string shortPath, [Out] char[] longPath, uint bufferLength);

    [DllImport("advapi32.dll", SetLastError = true)]
    internal static extern int GetSecurityInfo(
        SafeFileHandle handle,
        int objectType,
        uint securityInformation,
        IntPtr owner,
        IntPtr group,
        IntPtr dacl,
        IntPtr sacl,
        out IntPtr securityDescriptor);

    [DllImport("advapi32.dll", SetLastError = true)]
    internal static extern int SetSecurityInfo(
        SafeFileHandle handle,
        int objectType,
        uint securityInformation,
        IntPtr owner,
        IntPtr group,
        byte[]? dacl,
        IntPtr sacl);

    [DllImport("advapi32.dll")]
    internal static extern uint GetSecurityDescriptorLength(IntPtr securityDescriptor);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool ConvertStringSecurityDescriptorToSecurityDescriptorW(
        string stringSecurityDescriptor,
        uint revision,
        out IntPtr securityDescriptor,
        IntPtr securityDescriptorSize);

    [DllImport("kernel32.dll")]
    internal static extern IntPtr LocalFree(IntPtr memory);

    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern Microsoft.Win32.SafeHandles.SafeProcessHandle OpenProcess(uint desiredAccess, [MarshalAs(UnmanagedType.Bool)] bool inheritHandle, int processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetExitCodeProcess(Microsoft.Win32.SafeHandles.SafeProcessHandle process, out uint exitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetProcessTimes(
        Microsoft.Win32.SafeHandles.SafeProcessHandle process,
        out long creationTime,
        out long exitTime,
        out long kernelTime,
        out long userTime);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern IntPtr CreateDesktopW(
        string desktop,
        IntPtr device,
        IntPtr devmode,
        uint flags,
        uint desiredAccess,
        ref SecurityAttributes securityAttributes);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool CloseDesktop(IntPtr desktop);

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern IntPtr GetProcessWindowStation();

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetUserObjectInformationW(
        IntPtr handle,
        int index,
        [Out] char[]? information,
        uint length,
        out uint lengthNeeded);

    [StructLayout(LayoutKind.Sequential)]
    internal struct SecurityAttributes
    {
        internal int length;
        internal IntPtr securityDescriptor;
        [MarshalAs(UnmanagedType.Bool)]
        internal bool inheritHandle;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    internal struct ByHandleFileInformation
    {
        internal uint fileAttributes;
        internal long creationTime;
        internal long lastAccessTime;
        internal long lastWriteTime;
        internal uint volumeSerialNumber;
        internal uint fileSizeHigh;
        internal uint fileSizeLow;
        internal uint numberOfLinks;
        internal uint fileIndexHigh;
        internal uint fileIndexLow;
    }
}
