using Microsoft.Win32.SafeHandles;

namespace DotBoxD.Hosting.Capabilities.Storage;

internal enum StorageEntryKind
{
    Missing,
    File,
    Directory,
    // Symbolic links, junctions, other reparse points, FIFOs, sockets and devices.
    Other
}

internal readonly record struct StorageEntry(string Name, StorageEntryKind Kind, long Length);

/// <summary>
/// A directory pinned by handle. Every child operation is relative to that handle and never follows
/// a link in its final component, so renaming, replacing or converting a pinned directory into a link
/// after pinning cannot redirect the operation outside the directory.
/// </summary>
internal abstract class StorageDirectory : IDisposable
{
    /// <summary>Opens every component of an absolute path without following links.</summary>
    public static StorageDirectory Pin(string directory)
    {
        if (OperatingSystem.IsWindows())
        {
            return WindowsStorageDirectory.Pin(directory);
        }

        if (OperatingSystem.IsLinux())
        {
            return LinuxStorageDirectory.Pin(directory);
        }

        throw new PlatformNotSupportedException("Broker storage requires directory pinning on Windows or Linux.");
    }

    /// <summary>The path the operating system reports for the pinned directory handle.</summary>
    public abstract string CanonicalPath { get; }

    /// <summary>Describes a child without following links.</summary>
    public abstract StorageEntry Stat(string name);

    /// <summary>Opens an existing regular child file for reading; links and special files are rejected.</summary>
    public abstract SafeFileHandle OpenRead(string name);

    /// <summary>Exclusively creates a new private child file for writing.</summary>
    public abstract SafeFileHandle CreateTemporary(string name);

    /// <summary>Atomically renames a temporary child over <paramref name="name"/> within this directory.</summary>
    public abstract void Replace(SafeFileHandle temporary, string temporaryName, string name);

    /// <summary>Removes a temporary child created by <see cref="CreateTemporary"/>.</summary>
    public abstract void DeleteTemporary(SafeFileHandle temporary, string temporaryName);

    /// <summary>Removes a regular child file without following links.</summary>
    public abstract void DeleteFile(string name);

    /// <summary>Lists children with their kinds and sizes without following links.</summary>
    public abstract IReadOnlyList<StorageEntry> Enumerate();

    /// <summary>Opens a child directory relative to this handle; links are rejected.</summary>
    public abstract StorageDirectory OpenChild(string name);

    public abstract void Dispose();

    internal static CapabilityStorageException NotRegular()
        => new("Storage path is not a regular file.");

    internal static CapabilityStorageException NotPrivate()
        => new("Storage requires a private local directory without links.");
}
