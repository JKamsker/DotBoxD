using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;
using static DotBoxD.Kernels.Runtime.PinnedFiles.LinuxPinnedNative;

namespace DotBoxD.Kernels.Runtime.PinnedFiles;

/// <summary>
/// Linux directory lease. Components are opened with openat and O_NOFOLLOW from the root
/// descriptor, and every child operation (statx, openat, renameat, unlinkat) is relative to the
/// pinned descriptor with symbolic links never followed.
/// </summary>
[SupportedOSPlatform("linux")]
internal sealed class LinuxPinnedDirectory : PinnedDirectory
{
    private const uint OwnerReadWrite = 384; // 0600
    private readonly SafeFileHandle _handle;
    private string? _canonicalPath;

    private LinuxPinnedDirectory(SafeFileHandle handle) => _handle = handle;

    private int Descriptor => (int)_handle.DangerousGetHandle();

    public override string CanonicalPath => _canonicalPath ??= ReadCanonicalPath();

    public static new LinuxPinnedDirectory Pin(string directory)
    {
        if (!directory.StartsWith('/'))
        {
            throw NotPrivate();
        }

        var fd = open("/", ReadOnly | LinuxPinnedNative.Directory | CloseOnExec, 0);
        if (fd < 0)
        {
            throw Error(Marshal.GetLastPInvokeError());
        }

        var current = new LinuxPinnedDirectory(new SafeFileHandle(fd, ownsHandle: true));
        try
        {
            foreach (var component in directory.Split('/', StringSplitOptions.RemoveEmptyEntries))
            {
                var next = (LinuxPinnedDirectory)current.OpenChild(component);
                current.Dispose();
                current = next;
            }

            return current;
        }
        catch
        {
            current.Dispose();
            throw;
        }
    }

    public static new LinuxPinnedDirectory PinRoot(string root)
    {
        // Ancestors are host configuration and resolve normally; O_NOFOLLOW rejects a root that is a link.
        if (!root.StartsWith('/'))
        {
            throw NotPrivate();
        }

        var fd = open(root, ReadOnly | LinuxPinnedNative.Directory | NoFollow | CloseOnExec, 0);
        if (fd < 0)
        {
            var error = Marshal.GetLastPInvokeError();
            throw error == ErrorNoEntry ? new DirectoryNotFoundException("Directory was not found.") : Error(error);
        }

        return new LinuxPinnedDirectory(new SafeFileHandle(fd, ownsHandle: true));
    }

    public override PinnedEntry Stat(string name) => LinuxPinnedNative.Stat(Descriptor, name);

    public override SafeFileHandle OpenRead(string name)
    {
        // O_NONBLOCK keeps a FIFO from blocking the open; the descriptor check then rejects it.
        var fd = openat(Descriptor, name, ReadOnly | NoFollow | NonBlocking | CloseOnExec, 0);
        return VerifyRegular(fd);
    }

    public override SafeFileHandle CreateTemporary(string name)
    {
        var fd = openat(Descriptor, name, WriteOnly | Create | Exclusive | NoFollow | CloseOnExec, OwnerReadWrite);
        var handle = VerifyRegular(fd);
        if (fchmod((int)handle.DangerousGetHandle(), OwnerReadWrite) != 0)
        {
            var error = Marshal.GetLastPInvokeError();
            handle.Dispose();
            _ = unlinkat(Descriptor, name, 0);
            throw Error(error);
        }

        return handle;
    }

    public override void Replace(SafeFileHandle temporary, string temporaryName, string name, bool replaceExisting = true)
        => Rename(Descriptor, temporaryName, name, replaceExisting);

    public override void DeleteTemporary(SafeFileHandle temporary, string temporaryName) => DeleteFile(temporaryName);

    public override void DeleteFile(string name)
    {
        // unlinkat removes a link itself, never its target.
        if (unlinkat(Descriptor, name, 0) != 0)
        {
            throw Error(Marshal.GetLastPInvokeError());
        }
    }

    public override IReadOnlyList<PinnedEntry> Enumerate()
    {
        // The proc descriptor link names the pinned directory itself, so listing it cannot be redirected.
        var entries = new List<PinnedEntry>();
        foreach (var path in System.IO.Directory.EnumerateFileSystemEntries($"/proc/self/fd/{Descriptor}"))
        {
            entries.Add(Stat(Path.GetFileName(path)));
        }

        return entries;
    }

    public override PinnedDirectory OpenChild(string name)
    {
        if (name is "." or ".." || name.Contains('/'))
        {
            throw NotPrivate();
        }

        var fd = openat(Descriptor, name, ReadOnly | LinuxPinnedNative.Directory | NoFollow | CloseOnExec, 0);
        if (fd < 0)
        {
            throw Error(Marshal.GetLastPInvokeError());
        }

        return new LinuxPinnedDirectory(new SafeFileHandle(fd, ownsHandle: true));
    }

    public override void Dispose() => _handle.Dispose();

    private string ReadCanonicalPath()
        => new FileInfo($"/proc/self/fd/{Descriptor}").LinkTarget is { } target && target.StartsWith('/') &&
           !target.EndsWith(" (deleted)", StringComparison.Ordinal)
            ? target
            : throw NotPrivate();

    private static SafeFileHandle VerifyRegular(int fd)
    {
        if (fd < 0)
        {
            var error = Marshal.GetLastPInvokeError();
            throw error == ErrorLoop ? NotRegular() : Error(error);
        }

        var handle = new SafeFileHandle(fd, ownsHandle: true);
        try
        {
            var entry = StatDescriptor(fd);
            if (entry.Kind != PinnedEntryKind.File)
            {
                throw NotRegular();
            }

            return entry.Links > 1 ? throw HardLinked() : handle;
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }
}
