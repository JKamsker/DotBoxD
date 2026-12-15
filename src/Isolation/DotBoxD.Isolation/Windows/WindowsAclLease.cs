using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace DotBoxD.Isolation;

/// <summary>Each launch owns only the explicit grants for its newly created package SID.</summary>
[SupportedOSPlatform("windows")]
internal sealed class WindowsAclLease : IDisposable
{
    // Serialize read/modify/write across launches that share a dependency directory.
    private static readonly Lock Gate = new();
    private readonly SecurityIdentifier _sid;
    private readonly List<FileSystemInfo> _granted = [];

    private WindowsAclLease(SecurityIdentifier sid) => _sid = sid;

    public static WindowsAclLease Create(IsolationProfile profile, SecurityIdentifier appContainerSid)
    {
        var lease = new WindowsAclLease(appContainerSid);
        try
        {
            foreach (var path in profile.ReadPaths)
                lease.AddPath(path, writable: false);
            foreach (var path in profile.WritePaths)
                lease.AddPath(path, writable: true);
            return lease;
        }
        catch
        {
            lease.Dispose();
            throw;
        }
    }

    private static bool RequiresGrant(string fullPath, bool writable)
    {
        ValidatePath(fullPath);
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var systemPath = IsWithin(windows, fullPath);
        var programFiles = IsWithin(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), fullPath) ||
            IsWithin(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), fullPath);
        if (!writable && (programFiles || (systemPath && File.Exists(fullPath))))
            return false;

        if (systemPath || programFiles || Path.GetPathRoot(fullPath) == fullPath)
            throw new WorkerLaunchException("Cannot change permissions on protected system paths.");

        return true;
    }

    private void AddPath(string path, bool writable)
    {
        var fullPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (!RequiresGrant(fullPath, writable))
            return;

        FileSystemInfo entry = Directory.Exists(fullPath) ? new DirectoryInfo(fullPath) : new FileInfo(fullPath);
        var rights = writable ? FileSystemRights.Modify : FileSystemRights.ReadAndExecute;
        var inheritance = entry is DirectoryInfo
            ? InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit
            : InheritanceFlags.None;
        var grant = new FileSystemAccessRule(_sid, rights | FileSystemRights.Synchronize,
            inheritance, PropagationFlags.None, AccessControlType.Allow);
        lock (Gate)
        {
            try
            {
                var security = ReadAccess(entry);
                security.AddAccessRule(grant);
                _granted.Add(entry);
                WriteAccess(entry, security);
            }
            catch (UnauthorizedAccessException exception)
            {
                throw new WorkerLaunchException("Unable to grant the AppContainer path lease.", exception);
            }
        }
    }

    internal static void ValidatePath(string path)
    {
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal) ||
            !Path.Exists(path))
            throw new WorkerLaunchException("Windows isolation requires existing absolute local paths.");

        for (string? current = path; current is not null; current = Path.GetDirectoryName(current))
        {
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new WorkerLaunchException("Windows isolation paths cannot traverse reparse points.");
        }
    }

    private static bool IsWithin(string root, string path) =>
        !string.IsNullOrEmpty(root) && (string.Equals(root, path, StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));

    private static FileSystemSecurity ReadAccess(FileSystemInfo entry) =>
        entry is DirectoryInfo directory
            ? directory.GetAccessControl(AccessControlSections.Access)
            : ((FileInfo)entry).GetAccessControl(AccessControlSections.Access);

    private static void WriteAccess(FileSystemInfo entry, FileSystemSecurity security)
    {
        if (entry is DirectoryInfo directory)
            directory.SetAccessControl((DirectorySecurity)security);
        else
            ((FileInfo)entry).SetAccessControl((FileSecurity)security);
    }

    public void Dispose()
    {
        lock (Gate)
        {
            foreach (var entry in _granted)
            {
                try
                {
                    ValidatePath(entry.FullName);
                    var current = ReadAccess(entry);
                    current.PurgeAccessRules(_sid);
                    WriteAccess(entry, current);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or WorkerLaunchException
                    or System.Security.SecurityException or InvalidOperationException)
                {
                    // Best effort on exit. Never restore an old descriptor over other workers' grants.
                }
            }

            _granted.Clear();
        }
    }
}
