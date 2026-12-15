using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace DotBoxD.Isolation;

/// <summary>Stable identity of a file system object (volume serial and file index).</summary>
internal readonly record struct WindowsFileId(uint Volume, ulong Index)
{
    public override string ToString() => $"{Volume:x8}:{Index:x16}";

    public static bool TryParse(string value, out WindowsFileId id)
    {
        id = default;
        var parts = value.Split(':');
        if (parts.Length != 2 ||
            !uint.TryParse(parts[0], System.Globalization.NumberStyles.HexNumber, null, out var volume) ||
            !ulong.TryParse(parts[1], System.Globalization.NumberStyles.HexNumber, null, out var index))
        {
            return false;
        }

        id = new WindowsFileId(volume, index);
        return true;
    }
}

/// <summary>
/// An opened, non-reparse file system object. Validation, canonicalization and DACL edits all
/// use this handle, so a rename or link swap after validation cannot redirect the grant.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class WindowsPathHandle : IDisposable
{
    private WindowsPathHandle(SafeFileHandle handle, string canonicalPath, WindowsFileId id, bool isDirectory)
    {
        Handle = handle;
        CanonicalPath = canonicalPath;
        Id = id;
        IsDirectory = isDirectory;
    }

    public SafeFileHandle Handle { get; }

    /// <summary>Drive-letter path resolved by the file system (long names, no links or substs).</summary>
    public string CanonicalPath { get; }

    public WindowsFileId Id { get; }

    public bool IsDirectory { get; }

    /// <summary>Opens a host-supplied path and rejects anything that resolves through a link or alias.</summary>
    public static WindowsPathHandle OpenValidated(string path, bool writeDac)
    {
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal) ||
            path.Contains('\0', StringComparison.Ordinal))
        {
            throw new WorkerLaunchException($"Windows isolation requires an absolute local path: '{path}'.");
        }

        var fullPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        var handle = TryOpen(fullPath, writeDac, out var error)
            ?? throw new WorkerLaunchException(
                $"Windows isolation cannot open '{fullPath}' (Win32 error {error}). Paths must exist.");
        if (!handle.IsReparsePoint && PathsEqual(LongPath(fullPath), handle.CanonicalPath))
        {
            return handle;
        }

        handle.Dispose();
        throw new WorkerLaunchException(
            $"Windows isolation path '{fullPath}' traverses a reparse point, junction, mount point or " +
            "substituted drive. Grant the canonical directory instead.");
    }

    /// <summary>Opens an entry for a tree walk. Returns null when it disappeared or cannot be opened.</summary>
    public static WindowsPathHandle? TryOpen(string path, bool writeDac, out int error)
    {
        var access = WindowsSecurityNative.ReadControl | WindowsSecurityNative.FileReadAttributes |
            (writeDac ? WindowsSecurityNative.WriteDac : 0);
        // No delete sharing: a granted root cannot be renamed or removed while its lease is live.
        var handle = WindowsSecurityNative.CreateFileW(
            path,
            access,
            WindowsSecurityNative.FileShareRead | WindowsSecurityNative.FileShareWrite,
            IntPtr.Zero,
            WindowsSecurityNative.OpenExisting,
            WindowsSecurityNative.FileFlagBackupSemantics | WindowsSecurityNative.FileFlagOpenReparsePoint,
            IntPtr.Zero);
        if (handle.IsInvalid)
        {
            error = Marshal.GetLastWin32Error();
            handle.Dispose();
            return null;
        }

        try
        {
            if (!WindowsSecurityNative.GetFileInformationByHandle(handle, out var information))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Unable to query a granted path.");
            }

            var canonical = FinalPath(handle);
            error = 0;
            return new WindowsPathHandle(
                handle,
                canonical,
                new WindowsFileId(information.volumeSerialNumber,
                    ((ulong)information.fileIndexHigh << 32) | information.fileIndexLow),
                (information.fileAttributes & WindowsSecurityNative.FileAttributeDirectory) != 0)
            {
                IsReparsePoint = (information.fileAttributes & WindowsSecurityNative.FileAttributeReparsePoint) != 0,
                LinkCount = information.numberOfLinks
            };
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    public bool IsReparsePoint { get; private init; }

    public uint LinkCount { get; private init; }

    public static bool PathsEqual(string left, string right)
        => string.Equals(
            Path.TrimEndingDirectorySeparator(left),
            Path.TrimEndingDirectorySeparator(right),
            StringComparison.OrdinalIgnoreCase);

    public static bool IsWithin(string root, string path)
    {
        root = Path.TrimEndingDirectorySeparator(root);
        path = Path.TrimEndingDirectorySeparator(path);
        return string.Equals(root, path, StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
            (Path.EndsInDirectorySeparator(root) && path.StartsWith(root, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Opens the same object again with WRITE_DAC. This handle denies delete sharing, so the object
    /// cannot be renamed away meanwhile, and the file ID check rejects any other object.
    /// </summary>
    public WindowsPathHandle ReopenForWriteDac()
    {
        var handle = TryOpen(CanonicalPath, writeDac: true, out var error)
            ?? throw new WorkerLaunchException(
                $"Unable to open '{CanonicalPath}' to change its permissions (Win32 error {error}).");
        if (handle.Id == Id && !handle.IsReparsePoint)
        {
            return handle;
        }

        handle.Dispose();
        throw new WorkerLaunchException($"'{CanonicalPath}' changed while its permissions were being granted.");
    }

    public void Dispose() => Handle.Dispose();

    private static string FinalPath(SafeFileHandle handle)
    {
        var buffer = new char[512];
        while (true)
        {
            var length = WindowsSecurityNative.GetFinalPathNameByHandleW(
                handle, buffer, (uint)buffer.Length, WindowsSecurityNative.FileNameNormalized);
            if (length == 0)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Unable to resolve the canonical path.");
            }

            if (length < buffer.Length)
            {
                var path = new string(buffer, 0, (int)length);
                if (path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase) ||
                    !path.StartsWith(@"\\?\", StringComparison.Ordinal) || path.Length < 7 || path[5] != ':')
                {
                    // Network shares and volumes without a drive letter are outside the supported model.
                    throw new WorkerLaunchException("Windows isolation paths must resolve to a local drive letter.");
                }

                return Path.TrimEndingDirectorySeparator(path[4..]);
            }

            buffer = new char[length];
        }
    }

    private static string LongPath(string fullPath)
    {
        var buffer = new char[512];
        while (true)
        {
            var length = WindowsSecurityNative.GetLongPathNameW(fullPath, buffer, (uint)buffer.Length);
            if (length == 0)
            {
                return fullPath;
            }

            if (length < buffer.Length)
            {
                return Path.TrimEndingDirectorySeparator(new string(buffer, 0, (int)length));
            }

            buffer = new char[length];
        }
    }
}
