using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Runtime.Bindings.FileSystem;
using DotBoxD.Kernels.Runtime.PinnedFiles;
using DotBoxD.Kernels.Sandbox;
using Microsoft.Win32.SafeHandles;

namespace DotBoxD.Kernels.Runtime.Bindings;

internal static class SafeFileWritePublisher
{
    private static readonly object[] PublishLocks = CreatePublishLocks();

    public static SafeFileWritePermission EnsureAllowed(
        CapabilityGrant grant,
        string fullPath,
        long byteCount)
    {
        var options = SafeFileGrantReader.Read(grant);
        var exists = File.Exists(fullPath);
        if (exists && !options.AllowOverwrite)
        {
            throw Error(SandboxErrorCode.PermissionDenied, "file.writeText denied: overwrite is not allowed");
        }

        if (!exists && !options.AllowCreate)
        {
            throw Error(SandboxErrorCode.PermissionDenied, "file.writeText denied: create is not allowed");
        }

        if (byteCount > options.MaxBytesPerRun)
        {
            throw Error(SandboxErrorCode.QuotaExceeded, "file.writeText denied: content exceeds write limit");
        }

        return new SafeFileWritePermission(options.AllowCreate, options.AllowOverwrite, exists);
    }

    public static void EnsureParentDirectory(
        string rootFull,
        string fullPath,
        SafeFileWritePermission permission)
    {
        var directory = Path.GetDirectoryName(fullPath);
        if (string.IsNullOrWhiteSpace(directory))
        {
            return;
        }

        var root = Path.TrimEndingDirectorySeparator(rootFull);
        var relative = Path.GetRelativePath(root, directory);
        if (SafeFileSystem.IsRootEscapeRelativePath(relative))
        {
            throw Error(SandboxErrorCode.PermissionDenied, "file access denied: path is outside the granted sandbox root");
        }

        if (relative is "." or "")
        {
            SafeFileSystem.EnsureNoReparsePoint(rootFull, fullPath);
            return;
        }

        var current = root;
        foreach (var part in relative.Split(
            new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar },
            StringSplitOptions.RemoveEmptyEntries))
        {
            current = EnsureParentPart(rootFull, current, part, permission);
        }

        if (!Directory.Exists(directory))
        {
            throw Error(SandboxErrorCode.PermissionDenied, "file.writeText denied: create is not allowed");
        }

        SafeFileSystem.EnsureNoReparsePoint(rootFull, fullPath);
    }

    private static string EnsureParentPart(
        string rootFull,
        string current,
        string part,
        SafeFileWritePermission permission)
    {
        var next = Path.Combine(current, part);
        if (Directory.Exists(next) || File.Exists(next))
        {
            SafeFileSystem.EnsureNoReparsePoint(rootFull, next);
            return next;
        }

        if (!permission.AllowCreate)
        {
            throw Error(SandboxErrorCode.PermissionDenied, "file.writeText denied: create is not allowed");
        }

        FileSystem.SafeFileSystem.InvokeBeforeDirectoryCreateForTests(next);
        if (Directory.Exists(next) || File.Exists(next))
        {
            SafeFileSystem.EnsureNoReparsePoint(rootFull, next);
            return next;
        }

        Directory.CreateDirectory(next);
        SafeFileSystem.EnsureNoReparsePoint(rootFull, next);
        return next;
    }

    /// <summary>
    /// Writes a temporary file next to the target and renames it into place, all relative to the pinned
    /// parent directory, so a link swapped in after the path checks cannot redirect the write.
    /// </summary>
    public static async ValueTask WriteAsync(
        SandboxContext context,
        SafeFileResolvedPath resolved,
        byte[] bytes,
        SafeFileWritePermission permission,
        CancellationToken cancellationToken)
    {
        const string bindingId = "file.writeText";
        using var directory = SafeFilePinnedIo.OpenParent(resolved.RootFull, resolved.FullPath, bindingId);
        var leaf = Path.GetFileName(resolved.FullPath);
        var temporaryName = leaf + ".tmp-" + FileSystem.SafeFileSystem.CreateTempSuffix();
        FileSystem.SafeFileSystem.BeforeTempCreateForTests.Value?.Invoke();
        SafeFilePinnedIo.BeforeLeafAccess(resolved.FullPath);
        using var temporary = SafeFilePinnedIo.Translate(bindingId, () => directory.CreateTemporary(temporaryName));
        var committed = false;
        try
        {
            await RandomAccess.WriteAsync(temporary, bytes, 0, cancellationToken).ConfigureAwait(false);
            SafeFilePinnedIo.AfterLeafAccess(resolved.FullPath);
            context.CancellationToken.ThrowIfCancellationRequested();
            context.Budget.CheckDeadline();
            lock (GetPublishLock(resolved.FullPath))
            {
                SafeFilePinnedIo.Translate(bindingId, () => Publish(directory, temporary, temporaryName, leaf, permission));
            }

            committed = true;
            context.Budget.CheckDeadline();
        }
        finally
        {
            if (!committed)
            {
                TryDeleteTemporary(directory, temporary, temporaryName);
            }
        }
    }

    private static void Publish(
        PinnedDirectory directory, SafeFileHandle temporary, string temporaryName, string leaf, SafeFileWritePermission permission)
    {
        var target = directory.Stat(leaf);
        if (target.Kind is PinnedEntryKind.Directory or PinnedEntryKind.Other)
        {
            throw Error(SandboxErrorCode.PermissionDenied, "file access denied: reparse points are not allowed");
        }

        if (target.Links > 1)
        {
            throw Error(SandboxErrorCode.PermissionDenied, "file access denied: hard links are not allowed");
        }

        EnsurePublishAllowed(target.Kind == PinnedEntryKind.File, permission);
        try
        {
            // Without overwrite permission the rename itself refuses an existing target.
            directory.Replace(temporary, temporaryName, leaf, replaceExisting: permission.AllowOverwrite);
        }
        catch (PinnedPathException ex) when (ex.Failure == PinnedPathFailure.Exists)
        {
            throw Error(SandboxErrorCode.PermissionDenied, "file.writeText denied: overwrite is not allowed");
        }
    }

    private static void TryDeleteTemporary(PinnedDirectory directory, SafeFileHandle temporary, string temporaryName)
    {
        try
        {
            directory.DeleteTemporary(temporary, temporaryName);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static SandboxRuntimeException Error(SandboxErrorCode code, string message)
        => new(new SandboxError(code, message));

    private static void EnsurePublishAllowed(bool exists, SafeFileWritePermission permission)
    {
        if (exists && !permission.AllowOverwrite)
        {
            throw Error(SandboxErrorCode.PermissionDenied, "file.writeText denied: overwrite is not allowed");
        }

        if (!exists && !permission.AllowCreate)
        {
            throw Error(SandboxErrorCode.PermissionDenied, "file.writeText denied: create is not allowed");
        }
    }

    private static object GetPublishLock(string finalPath)
    {
        var hash = OperatingSystem.IsWindows()
            ? StringComparer.OrdinalIgnoreCase.GetHashCode(finalPath)
            : StringComparer.Ordinal.GetHashCode(finalPath);
        return PublishLocks[(hash & int.MaxValue) % PublishLocks.Length];
    }

    private static object[] CreatePublishLocks()
    {
        var locks = new object[64];
        for (var i = 0; i < locks.Length; i++)
        {
            locks[i] = new object();
        }

        return locks;
    }
}

internal sealed record SafeFileWritePermission(bool AllowCreate, bool AllowOverwrite, bool TargetExisted = false);
