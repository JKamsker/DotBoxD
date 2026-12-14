namespace DotBoxD.Kernels.Runtime;

using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

internal static partial class SafeFileNoFollow
{
    private const uint WindowsGenericRead = 0x80000000;
    private const uint WindowsGenericWrite = 0x40000000;
    private const uint WindowsFileShareRead = 0x00000001;
    private const uint WindowsFileShareWrite = 0x00000002;
    private const uint WindowsFileShareNone = 0x00000000;
    private const uint WindowsCreateNew = 1;
    private const uint WindowsOpenExisting = 3;
    private const uint WindowsFileAttributeReparsePoint = 0x00000400;
    private const uint WindowsFileAttributeNormal = 0x00000080;
    private const uint WindowsFileFlagOverlapped = 0x40000000;
    private const uint WindowsFileFlagOpenReparsePoint = 0x00200000;
    private const uint WindowsFileFlagBackupSemantics = 0x02000000;
    private const uint WindowsListDirectory = 0x00000001;
    private const uint WindowsFileFlagSequentialScan = 0x08000000;
    private const uint WindowsOpenFlags =
        WindowsFileAttributeNormal |
        WindowsFileFlagOverlapped |
        WindowsFileFlagOpenReparsePoint |
        WindowsFileFlagSequentialScan;
    private const int WindowsErrorFileNotFound = 2;
    private const int WindowsErrorPathNotFound = 3;
    private const int WindowsErrorAccessDenied = 5;
    private const int WindowsErrorFileExists = 80;
    private const int WindowsErrorAlreadyExists = 183;

    private const int UnixOpenWriteOnly = 0x1;
    private const uint UnixOwnerReadWriteMode = 384; // 0600

    // Deny delete sharing to prevent renames, but permit committing files within the directory.
    // Callers hold all ancestor handles until the leaf operation has completed.
    internal static SafeFileHandle PinWindowsDirectory(string path)
    {
        // Attribute-only opens do not participate in Windows share checks.
        var handle = CreateFileW(path, WindowsListDirectory, WindowsFileShareRead | WindowsFileShareWrite, IntPtr.Zero,
            WindowsOpenExisting, WindowsFileFlagBackupSemantics | WindowsFileFlagOpenReparsePoint, IntPtr.Zero);
        if (handle.IsInvalid || !GetFileInformationByHandle(handle, out var info))
        {
            var error = Marshal.GetLastWin32Error();
            handle.Dispose();
            throw WindowsOpenError(error);
        }

        var attributes = (FileAttributes)info.FileAttributes;
        if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
        {
            handle.Dispose();
            throw Denied();
        }

        return handle;
    }

    // Pin each directory component before using it as the parent for the next open.
    internal static SafeFileHandle PinLinuxDirectory(string directory)
    {
        const int directoryOnly = 0x10000;
        SafeFileHandle? parent = null;
        try
        {
            foreach (var component in directory.Split('/', StringSplitOptions.RemoveEmptyEntries))
            {
                var prefix = parent is null ? "/" : $"/proc/self/fd/{parent.DangerousGetHandle()}/";
                var fd = open(prefix + component, directoryOnly | LinuxOpenNoFollow | LinuxOpenCloseOnExec, 0);
                if (fd < 0)
                {
                    throw UnixOpenError(Marshal.GetLastWin32Error());
                }

                parent?.Dispose();
                parent = new SafeFileHandle((IntPtr)fd, ownsHandle: true);
            }

            return parent ?? throw new IOException("Storage requires a private directory.");
        }
        catch
        {
            parent?.Dispose();
            throw;
        }
    }

    private const int LinuxOpenNoFollow = 0x20000;
    private const int LinuxOpenCloseOnExec = 0x80000;
    private const int LinuxOpenNonBlocking = 0x800;
    private const int LinuxOpenCreate = 0x40;
    private const int LinuxOpenExclusive = 0x80;
    private const int LinuxErrorLoop = 40;
    private const int MacOpenNoFollow = 0x100;
    private const int MacOpenCloseOnExec = 0x1000000;
    private const int MacOpenNonBlocking = 4;
    private const int MacOpenCreate = 0x200;
    private const int MacOpenExclusive = 0x800;
    private const int MacErrorLoop = 62;
    private const int UnixErrorNoEntry = 2;
    private const int UnixErrorAccessDenied = 13;
    private const int UnixErrorExists = 17;
    private const int UnixErrorNotDirectory = 20;
    private const int UnixSeekCurrent = 1;

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern SafeFileHandle CreateFileW(
        string fileName,
        uint desiredAccess,
        uint shareMode,
        IntPtr securityAttributes,
        uint creationDisposition,
        uint flagsAndAttributes,
        IntPtr templateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandle(
        SafeFileHandle file,
        out ByHandleFileInformation fileInformation);

    [DllImport("libc", SetLastError = true, EntryPoint = "open")]
    private static extern int open(string pathname, int flags, uint mode);

    [DllImport("libc", SetLastError = true, EntryPoint = "fchmod")]
    private static extern int fchmod(int fd, uint mode);

    [DllImport("libc", SetLastError = true, EntryPoint = "close")]
    private static extern int close(int fd);

    [DllImport("libc", SetLastError = true, EntryPoint = "lseek")]
    private static extern long lseek(int fd, long offset, int whence);

    [StructLayout(LayoutKind.Sequential)]
    private struct ByHandleFileInformation
    {
        public uint FileAttributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME CreationTime;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastAccessTime;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastWriteTime;
        public uint VolumeSerialNumber;
        public uint FileSizeHigh;
        public uint FileSizeLow;
        public uint NumberOfLinks;
        public uint FileIndexHigh;
        public uint FileIndexLow;
    }
}
