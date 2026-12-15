using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;
using static DotBoxD.Hosting.Capabilities.Storage.LinuxStorageNative;

namespace DotBoxD.Hosting.Capabilities.Storage;

/// <summary>
/// Linux directory lease. Components are opened with openat and O_NOFOLLOW from the root
/// descriptor, and every child operation (statx, openat, renameat, unlinkat) is relative to the
/// pinned descriptor with symbolic links never followed.
/// </summary>
[SupportedOSPlatform("linux")]
internal sealed class LinuxStorageDirectory : StorageDirectory
{
    private const uint OwnerReadWrite = 384; // 0600
    private readonly SafeFileHandle _handle;
    private string? _canonicalPath;

    private LinuxStorageDirectory(SafeFileHandle handle) => _handle = handle;

    private int Descriptor => (int)_handle.DangerousGetHandle();

    public override string CanonicalPath => _canonicalPath ??= ReadCanonicalPath();

    public static new LinuxStorageDirectory Pin(string directory)
    {
        if (!directory.StartsWith('/'))
        {
            throw NotPrivate();
        }

        var fd = open("/", ReadOnly | LinuxStorageNative.Directory | CloseOnExec, 0);
        if (fd < 0)
        {
            throw Error(Marshal.GetLastPInvokeError());
        }

        var current = new LinuxStorageDirectory(new SafeFileHandle(fd, ownsHandle: true));
        try
        {
            foreach (var component in directory.Split('/', StringSplitOptions.RemoveEmptyEntries))
            {
                var next = (LinuxStorageDirectory)current.OpenChild(component);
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

    public override StorageEntry Stat(string name) => LinuxStorageNative.Stat(Descriptor, name);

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

    public override void Replace(SafeFileHandle temporary, string temporaryName, string name)
    {
        if (renameat(Descriptor, temporaryName, Descriptor, name) != 0)
        {
            throw Error(Marshal.GetLastPInvokeError());
        }
    }

    public override void DeleteTemporary(SafeFileHandle temporary, string temporaryName) => DeleteFile(temporaryName);

    public override void DeleteFile(string name)
    {
        // unlinkat removes a link itself, never its target.
        if (unlinkat(Descriptor, name, 0) != 0)
        {
            throw Error(Marshal.GetLastPInvokeError());
        }
    }

    public override IReadOnlyList<StorageEntry> Enumerate()
    {
        // The proc descriptor link names the pinned directory itself, so listing it cannot be redirected.
        var entries = new List<StorageEntry>();
        foreach (var path in System.IO.Directory.EnumerateFileSystemEntries($"/proc/self/fd/{Descriptor}"))
        {
            entries.Add(Stat(Path.GetFileName(path)));
        }

        return entries;
    }

    public override StorageDirectory OpenChild(string name)
    {
        if (name is "." or ".." || name.Contains('/'))
        {
            throw NotPrivate();
        }

        var fd = openat(Descriptor, name, ReadOnly | LinuxStorageNative.Directory | NoFollow | CloseOnExec, 0);
        if (fd < 0)
        {
            throw Error(Marshal.GetLastPInvokeError());
        }

        return new LinuxStorageDirectory(new SafeFileHandle(fd, ownsHandle: true));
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
            if (StatDescriptor(fd).Kind != StorageEntryKind.File)
            {
                throw NotRegular();
            }

            return handle;
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }
}
