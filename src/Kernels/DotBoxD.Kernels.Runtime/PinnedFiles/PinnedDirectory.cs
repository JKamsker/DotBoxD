using Microsoft.Win32.SafeHandles;

namespace DotBoxD.Kernels.Runtime.PinnedFiles;

internal enum PinnedEntryKind
{
    Missing,
    File,
    Directory,
    // Symbolic links, junctions, other reparse points, FIFOs, sockets and devices.
    Other
}

/// <summary>A child described without following links. <paramref name="Links"/> is 1 when unknown.</summary>
internal readonly record struct PinnedEntry(string Name, PinnedEntryKind Kind, long Length, long Links = 1);

internal enum PinnedPathFailure
{
    /// <summary>A path component is a link, reparse point or otherwise not a plain directory.</summary>
    Link,
    /// <summary>The file is a link, directory or special file.</summary>
    NotRegular,
    /// <summary>The file has more than one hard link.</summary>
    HardLink,
    /// <summary>The name already exists.</summary>
    Exists
}

/// <summary>Raised when a pinned operation meets a link, special file, hard link or existing name.</summary>
internal sealed class PinnedPathException(PinnedPathFailure failure, string message) : IOException(message)
{
    public PinnedPathFailure Failure { get; } = failure;
}

/// <summary>
/// A directory pinned by handle. Every child operation is relative to that handle and never follows
/// a link in its final component, so renaming, replacing or converting a pinned directory into a link
/// after pinning cannot redirect the operation outside the directory. Shared by the capability storage
/// broker and the IR file bindings.
/// </summary>
internal abstract class PinnedDirectory : IDisposable
{
    /// <summary>Opens every component of an absolute path from the volume root without following links.</summary>
    public static PinnedDirectory Pin(string directory)
    {
        if (OperatingSystem.IsWindows())
        {
            return WindowsPinnedDirectory.Pin(directory);
        }

        if (OperatingSystem.IsLinux())
        {
            return LinuxPinnedDirectory.Pin(directory);
        }

        throw new PlatformNotSupportedException("Pinned file access requires Windows or Linux.");
    }

    /// <summary>
    /// Opens a host-configured root directory. Its ancestors are trusted host configuration and are
    /// resolved normally; the root itself must be a directory and not a link.
    /// </summary>
    public static PinnedDirectory PinRoot(string root)
    {
        if (OperatingSystem.IsWindows())
        {
            return WindowsPinnedDirectory.PinRoot(root);
        }

        if (OperatingSystem.IsLinux())
        {
            return LinuxPinnedDirectory.PinRoot(root);
        }

        throw new PlatformNotSupportedException("Pinned file access requires Windows or Linux.");
    }

    /// <summary>The path the operating system reports for the pinned directory handle.</summary>
    public abstract string CanonicalPath { get; }

    /// <summary>Opens a descendant directory one component at a time; links are rejected.</summary>
    public PinnedDirectory OpenDescendant(IEnumerable<string> components)
    {
        PinnedDirectory? current = null;
        try
        {
            foreach (var component in components)
            {
                var next = (current ?? this).OpenChild(component);
                current?.Dispose();
                current = next;
            }

            return current ?? throw new ArgumentException("At least one component is required.", nameof(components));
        }
        catch
        {
            current?.Dispose();
            throw;
        }
    }

    /// <summary>Describes a child without following links.</summary>
    public abstract PinnedEntry Stat(string name);

    /// <summary>Opens an existing regular, singly linked child file for reading.</summary>
    public abstract SafeFileHandle OpenRead(string name);

    /// <summary>Exclusively creates a new private child file for writing.</summary>
    public abstract SafeFileHandle CreateTemporary(string name);

    /// <summary>
    /// Atomically renames a temporary child to <paramref name="name"/> within this directory, replacing
    /// an existing entry only when <paramref name="replaceExisting"/> is set.
    /// </summary>
    public abstract void Replace(SafeFileHandle temporary, string temporaryName, string name, bool replaceExisting = true);

    /// <summary>Removes a temporary child created by <see cref="CreateTemporary"/>.</summary>
    public abstract void DeleteTemporary(SafeFileHandle temporary, string temporaryName);

    /// <summary>Removes a regular child file without following links.</summary>
    public abstract void DeleteFile(string name);

    /// <summary>Lists children with their kinds and sizes without following links.</summary>
    public abstract IReadOnlyList<PinnedEntry> Enumerate();

    /// <summary>Opens a child directory relative to this handle; links are rejected.</summary>
    public abstract PinnedDirectory OpenChild(string name);

    public abstract void Dispose();

    internal static PinnedPathException NotRegular()
        => new(PinnedPathFailure.NotRegular, "Path is not a regular file.");

    internal static PinnedPathException NotPrivate()
        => new(PinnedPathFailure.Link, "Path contains a link or is not a local directory.");

    internal static PinnedPathException HardLinked()
        => new(PinnedPathFailure.HardLink, "File has more than one hard link.");

    internal static PinnedPathException AlreadyExists()
        => new(PinnedPathFailure.Exists, "Path already exists.");
}
