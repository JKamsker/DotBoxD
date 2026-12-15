using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;
using static DotBoxD.Kernels.Runtime.PinnedFiles.WindowsPinnedNative;

namespace DotBoxD.Kernels.Runtime.PinnedFiles;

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
internal sealed class WindowsPinnedDirectory : PinnedDirectory
{
    private const uint PinShare = ShareRead | ShareWrite;
    private const uint AnyShare = ShareRead | ShareWrite | ShareDelete;
    private const uint BackupSemantics = 0x02000000;
    private const uint OpenReparsePointFlag = 0x00200000;
    private readonly Stack<SafeFileHandle> _handles = new();
    private string? _canonicalPath;

    private WindowsPinnedDirectory() { }

    private SafeFileHandle Leaf => _handles.Peek();

    public override string CanonicalPath => _canonicalPath ??= GetFinalPath(Leaf);

    public static new WindowsPinnedDirectory Pin(string directory)
    {
        var root = LocalRoot(directory);
        if (root.Length >= directory.TrimEnd('\\', '/').Length)
        {
            throw NotPrivate();
        }

        var lease = Open(root, AnyShare);
        try
        {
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

    public static new WindowsPinnedDirectory PinRoot(string root)
    {
        // Ancestors are host configuration; only the root's own final component must not be a link.
        var volume = LocalRoot(root);
        return Open(root, volume.Length >= root.TrimEnd('\\', '/').Length ? AnyShare : PinShare);
    }

    public override PinnedEntry Stat(string name)
    {
        var status = OpenRelative(Leaf, name, ReadAttributes | Synchronize, AnyShare, OpenDisposition, OpenReparsePoint, out var handle);
        using (handle)
        {
            if (status is StatusObjectNameNotFound or StatusObjectPathNotFound)
            {
                return new PinnedEntry(name, PinnedEntryKind.Missing, 0);
            }

            ThrowIfFailed(status);
            var (attributes, length, links) = Query(handle);
            return (attributes & AttributeReparsePoint) != 0 ? new PinnedEntry(name, PinnedEntryKind.Other, 0, links)
                : (attributes & AttributeDirectory) != 0 ? new PinnedEntry(name, PinnedEntryKind.Directory, 0, links)
                : new PinnedEntry(name, PinnedEntryKind.File, length, links);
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

    public override void Replace(SafeFileHandle temporary, string temporaryName, string name, bool replaceExisting = true)
        => RenameInPlace(temporary, name, replaceExisting);

    public override void DeleteTemporary(SafeFileHandle temporary, string temporaryName)
        => MarkForDeletion(temporary);

    public override void DeleteFile(string name)
    {
        var status = OpenRelative(Leaf, name, Delete | ReadAttributes | Synchronize, AnyShare,
            OpenDisposition, NonDirectoryFile | OpenReparsePoint, out var handle);
        using (handle)
        {
            ThrowIfFailed(status);
            if ((Query(handle).Attributes & (AttributeDirectory | AttributeReparsePoint)) != 0)
            {
                throw NotRegular();
            }

            MarkForDeletion(handle);
        }
    }

    public override IReadOnlyList<PinnedEntry> Enumerate() => List(Leaf);

    public override PinnedDirectory OpenChild(string name)
    {
        var child = new WindowsPinnedDirectory();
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

    private static string LocalRoot(string directory)
    {
        var root = Path.GetPathRoot(directory);
        return string.IsNullOrEmpty(root) || !Path.IsPathFullyQualified(directory) ||
               root.StartsWith(@"\\", StringComparison.Ordinal) || root.StartsWith("//", StringComparison.Ordinal)
            ? throw NotPrivate()
            : root;
    }

    private static WindowsPinnedDirectory Open(string path, uint share)
    {
        var handle = CreateFile(path, DirectoryAccess, share, IntPtr.Zero, 3, BackupSemantics | OpenReparsePointFlag, IntPtr.Zero);
        var lease = new WindowsPinnedDirectory();
        lease._handles.Push(handle);
        try
        {
            if (handle.IsInvalid || (Query(handle).Attributes & (AttributeDirectory | AttributeReparsePoint)) != AttributeDirectory)
            {
                throw handle.IsInvalid && System.Runtime.InteropServices.Marshal.GetLastPInvokeError() is 2 or 3
                    ? new DirectoryNotFoundException("Directory was not found.")
                    : NotPrivate();
            }

            return lease;
        }
        catch
        {
            lease.Dispose();
            throw;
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
            if ((Query(handle).Attributes & (AttributeDirectory | AttributeReparsePoint)) != AttributeDirectory)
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
            var (attributes, _, links) = Query(handle);
            if ((attributes & (AttributeDirectory | AttributeReparsePoint)) != 0)
            {
                throw NotRegular();
            }

            return links > 1 ? throw HardLinked() : handle;
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }
}
