using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace DotBoxD.Kernels.Runtime.PinnedFiles;

[SupportedOSPlatform("windows")]
internal static class WindowsPinnedNative
{
    public const uint ListDirectory = 0x0001;
    public const uint Traverse = 0x0020;
    public const uint ReadAttributes = 0x0080;
    public const uint Delete = 0x00010000;
    public const uint Synchronize = 0x00100000;
    public const uint GenericReadAccess = 0x00120089;
    public const uint GenericWriteAccess = 0x00120116;
    public const uint DirectoryAccess = ListDirectory | Traverse | ReadAttributes | Synchronize;

    public const uint ShareRead = 0x1;
    public const uint ShareWrite = 0x2;
    public const uint ShareDelete = 0x4;

    public const uint OpenDisposition = 1;
    public const uint CreateDisposition = 2;

    public const uint DirectoryFile = 0x00000001;
    public const uint SynchronousIo = 0x00000020;
    public const uint NonDirectoryFile = 0x00000040;
    public const uint OpenReparsePoint = 0x00200000;

    public const uint AttributeDirectory = 0x10;
    public const uint AttributeReparsePoint = 0x400;

    private const uint ObjectCaseInsensitive = 0x40;
    private const uint FileAttributeNormal = 0x80;
    private const int FileRenameInformation = 10;
    private const int FileDispositionInformation = 13;
    private const int FileFullDirectoryInfo = 14;
    private const int FileFullDirectoryRestartInfo = 15;
    private const int ErrorNoMoreFiles = 18;

    public const int StatusObjectNameNotFound = unchecked((int)0xC0000034);
    public const int StatusObjectPathNotFound = unchecked((int)0xC000003A);
    private const int StatusFileIsADirectory = unchecked((int)0xC00000BA);
    private const int StatusObjectNameCollision = unchecked((int)0xC0000035);
    private const int StatusNotADirectory = unchecked((int)0xC0000103);
    private const int StatusReparsePointNotResolved = unchecked((int)0xC0000280);

    /// <summary>Opens one path component relative to a pinned directory handle.</summary>
    public static int OpenRelative(
        SafeFileHandle parent, string name, uint access, uint share, uint disposition, uint options, out SafeFileHandle handle)
    {
        var nameBuffer = Marshal.StringToHGlobalUni(name);
        var unicode = Marshal.AllocHGlobal(Marshal.SizeOf<UnicodeString>());
        var added = false;
        try
        {
            parent.DangerousAddRef(ref added);
            Marshal.StructureToPtr(new UnicodeString
            {
                Length = checked((ushort)(name.Length * 2)),
                MaximumLength = checked((ushort)(name.Length * 2)),
                Buffer = nameBuffer
            }, unicode, fDeleteOld: false);
            var attributes = new ObjectAttributes
            {
                Length = Marshal.SizeOf<ObjectAttributes>(),
                RootDirectory = parent.DangerousGetHandle(),
                ObjectName = unicode,
                Attributes = ObjectCaseInsensitive
            };
            return NtCreateFile(out handle, access, ref attributes, out _, IntPtr.Zero, FileAttributeNormal,
                share, disposition, options | SynchronousIo, IntPtr.Zero, 0);
        }
        finally
        {
            if (added)
            {
                parent.DangerousRelease();
            }

            Marshal.FreeHGlobal(unicode);
            Marshal.FreeHGlobal(nameBuffer);
        }
    }

    public static (uint Attributes, long Length, long Links) Query(SafeFileHandle handle)
    {
        if (!GetFileInformationByHandle(handle, out var info))
        {
            throw new IOException("File metadata could not be read.");
        }

        return (info.FileAttributes, ((long)info.FileSizeHigh << 32) | info.FileSizeLow, info.NumberOfLinks);
    }

    /// <summary>Renames within the handle's own directory; no path is resolved.</summary>
    public static void RenameInPlace(SafeFileHandle file, string name, bool replaceExisting)
    {
        var nameBytes = Encoding.Unicode.GetBytes(name);
        var nameOffset = (2 * IntPtr.Size) + sizeof(int);
        var size = nameOffset + nameBytes.Length + sizeof(char);
        var buffer = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.Copy(new byte[size], 0, buffer, size);
            Marshal.WriteInt32(buffer, 0, replaceExisting ? 1 : 0); // ReplaceIfExists
            Marshal.WriteInt32(buffer, 2 * IntPtr.Size, nameBytes.Length);
            Marshal.Copy(nameBytes, 0, buffer + nameOffset, nameBytes.Length);
            // NtSetInformationFile is used directly: with a relative name and no root handle it renames in
            // place, whereas the Win32 wrapper expands a relative name against the process directory.
            ThrowIfFailed(NtSetInformationFile(file, out _, buffer, (uint)size, FileRenameInformation));
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    public static void MarkForDeletion(SafeFileHandle file)
    {
        var buffer = Marshal.AllocHGlobal(sizeof(int));
        try
        {
            Marshal.WriteInt32(buffer, 0, 1); // DeleteFile
            ThrowIfFailed(NtSetInformationFile(file, out _, buffer, sizeof(int), FileDispositionInformation));
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    public static string GetFinalPath(SafeFileHandle handle)
    {
        var buffer = new char[512];
        while (true)
        {
            var length = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Length, 0);
            if (length == 0)
            {
                throw new IOException("File directory path could not be read.");
            }

            if (length < buffer.Length)
            {
                var path = new string(buffer, 0, (int)length);
                return path.StartsWith(@"\\?\", StringComparison.Ordinal) && !path.StartsWith(@"\\?\UNC\", StringComparison.Ordinal)
                    ? path[4..]
                    : throw PinnedDirectory.NotPrivate();
            }

            buffer = new char[length];
        }
    }

    /// <summary>Lists a directory through its handle; reparse points are reported, never traversed.</summary>
    public static List<PinnedEntry> List(SafeFileHandle directory)
    {
        var entries = new List<PinnedEntry>();
        const int size = 64 * 1024;
        var buffer = Marshal.AllocHGlobal(size);
        try
        {
            var infoClass = FileFullDirectoryRestartInfo;
            while (GetFileInformationByHandleEx(directory, infoClass, buffer, size))
            {
                infoClass = FileFullDirectoryInfo;
                var offset = 0;
                while (true)
                {
                    var entry = buffer + offset;
                    var name = Marshal.PtrToStringUni(entry + 68, Marshal.ReadInt32(entry, 60) / 2);
                    if (name is not "." and not "..")
                    {
                        var attributes = (uint)Marshal.ReadInt32(entry, 56);
                        var kind = (attributes & AttributeReparsePoint) != 0 ? PinnedEntryKind.Other
                            : (attributes & AttributeDirectory) != 0 ? PinnedEntryKind.Directory
                            : PinnedEntryKind.File;
                        entries.Add(new PinnedEntry(name, kind, kind == PinnedEntryKind.File ? Marshal.ReadInt64(entry, 40) : 0));
                    }

                    var next = Marshal.ReadInt32(entry, 0);
                    if (next == 0)
                    {
                        break;
                    }

                    offset += next;
                }
            }

            if (Marshal.GetLastWin32Error() != ErrorNoMoreFiles)
            {
                throw new IOException("File directory could not be listed.");
            }

            return entries;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    public static void ThrowIfFailed(int status)
    {
        if (status < 0)
        {
            throw status switch
            {
                StatusObjectNameNotFound or StatusObjectPathNotFound => new FileNotFoundException("File file was not found."),
                StatusFileIsADirectory => PinnedDirectory.NotRegular(),
                StatusObjectNameCollision => PinnedDirectory.AlreadyExists(),
                StatusNotADirectory or StatusReparsePointNotResolved => PinnedDirectory.NotPrivate(),
                _ => new IOException("File operation failed.", RtlNtStatusToDosError(status))
            };
        }
    }

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, CharSet = CharSet.Unicode)]
    public static extern SafeFileHandle CreateFile(
        string fileName, uint desiredAccess, uint shareMode, IntPtr securityAttributes,
        uint creationDisposition, uint flagsAndAttributes, IntPtr templateFile);

    [DllImport("ntdll.dll")]
    private static extern int NtCreateFile(
        out SafeFileHandle fileHandle, uint desiredAccess, ref ObjectAttributes objectAttributes,
        out IoStatusBlock ioStatusBlock, IntPtr allocationSize, uint fileAttributes, uint shareAccess,
        uint createDisposition, uint createOptions, IntPtr eaBuffer, uint eaLength);

    [DllImport("ntdll.dll")]
    private static extern int NtSetInformationFile(
        SafeFileHandle fileHandle, out IoStatusBlock ioStatusBlock, IntPtr fileInformation, uint length, int fileInformationClass);

    [DllImport("ntdll.dll")]
    private static extern int RtlNtStatusToDosError(int status);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle file, out ByHandleFileInformation information);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandleEx(SafeFileHandle file, int informationClass, IntPtr buffer, int size);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern uint GetFinalPathNameByHandleW(SafeFileHandle file, [Out] char[] buffer, uint length, uint flags);

    [StructLayout(LayoutKind.Sequential)]
    private struct UnicodeString
    {
        public ushort Length;
        public ushort MaximumLength;
        public IntPtr Buffer;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ObjectAttributes
    {
        public int Length;
        public IntPtr RootDirectory;
        public IntPtr ObjectName;
        public uint Attributes;
        public IntPtr SecurityDescriptor;
        public IntPtr SecurityQualityOfService;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IoStatusBlock
    {
        public IntPtr Status;
        public IntPtr Information;
    }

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
