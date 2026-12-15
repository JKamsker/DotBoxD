using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace DotBoxD.Kernels.Runtime.PinnedFiles;

[SupportedOSPlatform("linux")]
internal static class LinuxPinnedNative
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
    private const int LinksOffset = 16;
    private const uint RenameNoReplace = 1;
    private const int ErrorExists = 17;
    private const int ErrorInvalid = 22;
    private const int ErrorNoSystemCall = 38;
    private const ushort TypeMask = 0xF000;
    private const ushort TypeRegular = 0x8000;
    private const ushort TypeDirectory = 0x4000;

    // O_DIRECTORY and O_NOFOLLOW differ between the x86 and Arm Linux ABIs.
    public static int Directory { get; } = IsArm ? 0x4000 : 0x10000;

    public static int NoFollow { get; } = IsArm ? 0x8000 : 0x20000;

    private static bool IsArm =>
        RuntimeInformation.ProcessArchitecture is Architecture.Arm or Architecture.Arm64;

    /// <summary>Describes <paramref name="name"/> relative to <paramref name="directory"/> without following links.</summary>
    public static PinnedEntry Stat(int directory, string name)
    {
        var buffer = new byte[StatxSize];
        if (statx(directory, name, SymlinkNoFollow, StatxBasic, buffer) != 0)
        {
            var error = Marshal.GetLastPInvokeError();
            if (error is ErrorNoEntry)
            {
                return new PinnedEntry(name, PinnedEntryKind.Missing, 0);
            }

            throw Error(error);
        }

        return Describe(name, buffer);
    }

    /// <summary>Describes an open descriptor.</summary>
    public static PinnedEntry StatDescriptor(int descriptor)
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
            ErrorNoEntry => new FileNotFoundException("File was not found."),
            ErrorLoop or ErrorNotDirectory => PinnedDirectory.NotPrivate(),
            ErrorExists => PinnedDirectory.AlreadyExists(),
            _ => new IOException("File operation failed.")
        };

    private static PinnedEntry Describe(string name, byte[] buffer)
    {
        var mode = BinaryPrimitives.ReadUInt16LittleEndian(buffer.AsSpan(ModeOffset));
        var kind = (mode & TypeMask) switch
        {
            TypeRegular => PinnedEntryKind.File,
            TypeDirectory => PinnedEntryKind.Directory,
            _ => PinnedEntryKind.Other
        };
        var length = kind == PinnedEntryKind.File
            ? checked((long)BinaryPrimitives.ReadUInt64LittleEndian(buffer.AsSpan(SizeOffset)))
            : 0;
        return new PinnedEntry(name, kind, length, BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(LinksOffset)));
    }

    /// <summary>Renames within one directory, failing with EEXIST when the target exists and replacement is off.</summary>
    public static void Rename(int directory, string from, string to, bool replaceExisting)
    {
        if (replaceExisting)
        {
            if (renameat(directory, from, directory, to) != 0)
            {
                throw Error(Marshal.GetLastPInvokeError());
            }

            return;
        }

        if (renameat2(directory, from, directory, to, RenameNoReplace) == 0)
        {
            return;
        }

        var error = Marshal.GetLastPInvokeError();
        if (error is not (ErrorInvalid or ErrorNoSystemCall))
        {
            throw Error(error);
        }

        // Filesystems without RENAME_NOREPLACE: linkat fails with EEXIST instead of replacing.
        if (linkat(directory, from, directory, to, 0) != 0)
        {
            throw Error(Marshal.GetLastPInvokeError());
        }

        _ = unlinkat(directory, from, 0);
    }

    [DllImport("libc", SetLastError = true, EntryPoint = "open")]
    public static extern int open(string pathname, int flags, uint mode);

    [DllImport("libc", SetLastError = true, EntryPoint = "openat")]
    public static extern int openat(int directory, string pathname, int flags, uint mode);

    [DllImport("libc", SetLastError = true, EntryPoint = "renameat")]
    public static extern int renameat(int oldDirectory, string oldPath, int newDirectory, string newPath);

    [DllImport("libc", SetLastError = true, EntryPoint = "renameat2")]
    private static extern int renameat2(int oldDirectory, string oldPath, int newDirectory, string newPath, uint flags);

    [DllImport("libc", SetLastError = true, EntryPoint = "linkat")]
    private static extern int linkat(int oldDirectory, string oldPath, int newDirectory, string newPath, int flags);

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
