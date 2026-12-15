using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;
using static DotBoxD.Hosting.Capabilities.Storage.WindowsStorageNative;

namespace DotBoxD.Hosting.Capabilities.Storage;

/// <summary>
/// Windows directory lease. Each component is opened relative to its pinned parent with
/// FILE_OPEN_REPARSE_POINT and verified through the handle, and leaf files are opened relative to
/// the pinned directory. Converting a pinned directory into a junction afterwards (possible with
/// FILE_WRITE_ATTRIBUTES, which share modes do not restrict) therefore cannot redirect any open.
/// Ancestors deny delete sharing so the leased path cannot be renamed while in use; write sharing
/// stays enabled because denying it neither prevents reparse conversion nor permits unrelated
/// processes to move files into shared ancestors such as the temporary directory.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class WindowsStorageDirectory : StorageDirectory
{
    private const uint PinShare = ShareRead | ShareWrite;
    private readonly Stack<SafeFileHandle> _handles = new();
    private string? _canonicalPath;

    private WindowsStorageDirectory() { }

    private SafeFileHandle Leaf => _handles.Peek();

    public override string CanonicalPath => _canonicalPath ??= GetFinalPath(Leaf);

    public static new WindowsStorageDirectory Pin(string directory)
    {
        var root = Path.GetPathRoot(directory);
        if (string.IsNullOrEmpty(root) || root.Length >= directory.TrimEnd('\\', '/').Length ||
            !Path.IsPathFullyQualified(directory) || root.StartsWith(@"\\", StringComparison.Ordinal) ||
            root.StartsWith("//", StringComparison.Ordinal))
        {
            throw NotPrivate();
        }

        var lease = new WindowsStorageDirectory();
        try
        {
            var volume = CreateFile(root, DirectoryAccess, ShareRead | ShareWrite | ShareDelete, IntPtr.Zero, 3,
                0x02000000 /* backup semantics */ | 0x00200000 /* open reparse point */, IntPtr.Zero);
            if (volume.IsInvalid)
            {
                volume.Dispose();
                throw NotPrivate();
            }

            lease._handles.Push(volume);
            foreach (var component in directory[root.Length..].Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries))
            {
                lease._handles.Push(lease.OpenDirectory(component));
            }

            return lease;
        }
        catch
        {
            lease.Dispose();
            throw;
        }
    }

    public override StorageEntry Stat(string name)
    {
        var status = OpenRelative(Leaf, name, ReadAttributes | Synchronize, ShareRead | ShareWrite | ShareDelete,
            OpenDisposition, OpenReparsePoint, out var handle);
        using (handle)
        {
            if (status is StatusObjectNameNotFound or StatusObjectPathNotFound)
            {
                return new StorageEntry(name, StorageEntryKind.Missing, 0);
            }

            ThrowIfFailed(status);
            var (attributes, length) = Query(handle);
            return (attributes & AttributeReparsePoint) != 0 ? new StorageEntry(name, StorageEntryKind.Other, 0)
                : (attributes & AttributeDirectory) != 0 ? new StorageEntry(name, StorageEntryKind.Directory, 0)
                : new StorageEntry(name, StorageEntryKind.File, length);
        }
    }

    public override SafeFileHandle OpenRead(string name)
    {
        // Delete sharing lets a concurrent write replace the file; this reader keeps the old contents.
        var status = OpenRelative(Leaf, name, GenericReadAccess, ShareRead | ShareDelete, OpenDisposition,
            NonDirectoryFile | OpenReparsePoint, out var handle);
        return VerifyRegular(status, handle);
    }

    public override SafeFileHandle CreateTemporary(string name)
    {
        var status = OpenRelative(Leaf, name, GenericWriteAccess | ReadAttributes | Delete, 0, CreateDisposition,
            NonDirectoryFile | OpenReparsePoint, out var handle);
        return VerifyRegular(status, handle);
    }

    public override void Replace(SafeFileHandle temporary, string temporaryName, string name)
        => RenameInPlace(temporary, name);

    public override void DeleteTemporary(SafeFileHandle temporary, string temporaryName)
        => MarkForDeletion(temporary);

    public override void DeleteFile(string name)
    {
        var status = OpenRelative(Leaf, name, Delete | ReadAttributes | Synchronize, ShareRead | ShareWrite | ShareDelete,
            OpenDisposition, NonDirectoryFile | OpenReparsePoint, out var handle);
        using var file = VerifyRegular(status, handle);
        MarkForDeletion(file);
    }

    public override IReadOnlyList<StorageEntry> Enumerate() => List(Leaf);

    public override StorageDirectory OpenChild(string name)
    {
        var child = new WindowsStorageDirectory();
        child._handles.Push(OpenDirectory(name));
        return child;
    }

    public override void Dispose()
    {
        while (_handles.TryPop(out var handle))
        {
            handle.Dispose();
        }
    }

    private SafeFileHandle OpenDirectory(string component)
    {
        if (component is "." or "..")
        {
            throw NotPrivate();
        }

        var status = OpenRelative(Leaf, component, DirectoryAccess, PinShare, OpenDisposition,
            DirectoryFile | OpenReparsePoint, out var handle);
        try
        {
            ThrowIfFailed(status);
            var (attributes, _) = Query(handle);
            if ((attributes & (AttributeDirectory | AttributeReparsePoint)) != AttributeDirectory)
            {
                throw NotPrivate();
            }

            return handle;
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    private static SafeFileHandle VerifyRegular(int status, SafeFileHandle handle)
    {
        try
        {
            ThrowIfFailed(status);
            var (attributes, _) = Query(handle);
            if ((attributes & (AttributeDirectory | AttributeReparsePoint)) != 0)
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
