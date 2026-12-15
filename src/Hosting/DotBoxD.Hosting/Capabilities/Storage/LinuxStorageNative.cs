using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace DotBoxD.Hosting.Capabilities.Storage;

[SupportedOSPlatform("linux")]
internal static class LinuxStorageNative
{
    public const int ReadOnly = 0x0;
    public const int WriteOnly = 0x1;
    public const int Create = 0x40;
    public const int Exclusive = 0x80;
    public const int NonBlocking = 0x800;
    public const int CloseOnExec = 0x80000;

    public const int ErrorNoEntry = 2;
    public const int ErrorNotDirectory = 20;
    public const int ErrorLoop = 40;

    private const int SymlinkNoFollow = 0x100;
    private const int EmptyPath = 0x1000;
    private const uint StatxBasic = 0x1 | 0x2 | 0x4 | 0x200; // type, mode, nlink, size
    private const int StatxSize = 256;
    private const int ModeOffset = 28;
    private const int SizeOffset = 40;
    private const ushort TypeMask = 0xF000;
    private const ushort TypeRegular = 0x8000;
    private const ushort TypeDirectory = 0x4000;

    // O_DIRECTORY and O_NOFOLLOW differ between the x86 and Arm Linux ABIs.
    public static int Directory { get; } = IsArm ? 0x4000 : 0x10000;

    public static int NoFollow { get; } = IsArm ? 0x8000 : 0x20000;

    private static bool IsArm =>
        RuntimeInformation.ProcessArchitecture is Architecture.Arm or Architecture.Arm64;

    /// <summary>Describes <paramref name="name"/> relative to <paramref name="directory"/> without following links.</summary>
    public static StorageEntry Stat(int directory, string name)
    {
        var buffer = new byte[StatxSize];
        if (statx(directory, name, SymlinkNoFollow, StatxBasic, buffer) != 0)
        {
            var error = Marshal.GetLastPInvokeError();
            if (error is ErrorNoEntry)
            {
                return new StorageEntry(name, StorageEntryKind.Missing, 0);
            }

            throw Error(error);
        }

        return Describe(name, buffer);
    }

    /// <summary>Describes an open descriptor.</summary>
    public static StorageEntry StatDescriptor(int descriptor)
    {
        var buffer = new byte[StatxSize];
        if (statx(descriptor, string.Empty, EmptyPath | SymlinkNoFollow, StatxBasic, buffer) != 0)
        {
            throw Error(Marshal.GetLastPInvokeError());
        }

        return Describe(string.Empty, buffer);
    }

    public static Exception Error(int error)
        => error switch
        {
            ErrorNoEntry => new FileNotFoundException("Storage file was not found."),
            ErrorLoop or ErrorNotDirectory => StorageDirectory.NotPrivate(),
            _ => new IOException("Storage operation failed.")
        };

    private static StorageEntry Describe(string name, byte[] buffer)
    {
        var mode = BinaryPrimitives.ReadUInt16LittleEndian(buffer.AsSpan(ModeOffset));
        var kind = (mode & TypeMask) switch
        {
            TypeRegular => StorageEntryKind.File,
            TypeDirectory => StorageEntryKind.Directory,
            _ => StorageEntryKind.Other
        };
        var length = kind == StorageEntryKind.File
            ? checked((long)BinaryPrimitives.ReadUInt64LittleEndian(buffer.AsSpan(SizeOffset)))
            : 0;
        return new StorageEntry(name, kind, length);
    }

    [DllImport("libc", SetLastError = true, EntryPoint = "open")]
    public static extern int open(string pathname, int flags, uint mode);

    [DllImport("libc", SetLastError = true, EntryPoint = "openat")]
    public static extern int openat(int directory, string pathname, int flags, uint mode);

    [DllImport("libc", SetLastError = true, EntryPoint = "renameat")]
    public static extern int renameat(int oldDirectory, string oldPath, int newDirectory, string newPath);

    [DllImport("libc", SetLastError = true, EntryPoint = "unlinkat")]
    public static extern int unlinkat(int directory, string pathname, int flags);

    [DllImport("libc", SetLastError = true, EntryPoint = "fchmod")]
    public static extern int fchmod(int descriptor, uint mode);

    [DllImport("libc", SetLastError = true, EntryPoint = "close")]
    public static extern int close(int descriptor);

    // statx has one layout on every architecture, unlike struct stat (glibc 2.28+, Linux 4.11+).
    [DllImport("libc", SetLastError = true, EntryPoint = "statx")]
    private static extern int statx(int directory, string pathname, int flags, uint mask, [Out] byte[] buffer);
}
