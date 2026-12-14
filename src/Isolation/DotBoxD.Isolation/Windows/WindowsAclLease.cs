using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace DotBoxD.Isolation;

[SupportedOSPlatform("windows")]
internal sealed class WindowsAclLease : IDisposable
{
    private readonly List<SecurityDescriptorBackup> _backups;
    private int _disposed;

    private WindowsAclLease(List<SecurityDescriptorBackup> backups) => _backups = backups;

    public static WindowsAclLease Create(IsolationProfile profile, SecurityIdentifier appContainerSid)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(appContainerSid);
        var backups = new List<SecurityDescriptorBackup>();
        try
        {
            foreach (var path in profile.ReadPaths)
            {
                AddPath(path, appContainerSid, writable: false, backups);
            }

            foreach (var path in profile.WritePaths)
            {
                AddPath(path, appContainerSid, writable: true, backups);
            }

            return new WindowsAclLease(backups);
        }
        catch
        {
            Restore(backups);
            throw;
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            Restore(_backups);
        }
    }

    private static void AddPath(
        string path,
        SecurityIdentifier appContainerSid,
        bool writable,
        ICollection<SecurityDescriptorBackup> backups)
    {
        var fullPath = Path.GetFullPath(path);
        ValidatePath(fullPath);
        if (ShouldSkipAcl(fullPath, writable))
        {
            return;
        }

        if (IsReservedPath(fullPath))
        {
            throw new WorkerLaunchException("Windows isolation paths must be existing, non-reparse paths outside protected system roots.");
        }

        if (Directory.Exists(fullPath))
        {
            AddDirectoryAcl(fullPath, appContainerSid, writable, backups);
            return;
        }

        AddFileAcl(fullPath, appContainerSid, writable, backups);
    }

    private static void ValidatePath(string path)
    {
        if (!Path.Exists(path) || HasReparsePoint(path))
        {
            throw new WorkerLaunchException("Windows isolation paths must be existing, non-reparse paths outside protected system roots.");
        }
    }

    private static bool ShouldSkipAcl(string path, bool writable)
        => !writable && (IsSystemFile(path) || IsDefaultReadablePath(path));

    private static void AddDirectoryAcl(
        string path,
        SecurityIdentifier appContainerSid,
        bool writable,
        ICollection<SecurityDescriptorBackup> backups)
    {
        var info = new DirectoryInfo(path);
        var security = info.GetAccessControl(AccessControlSections.Access);
        backups.Add(SecurityDescriptorBackup.ForDirectory(path, security.GetSecurityDescriptorBinaryForm()));
        security.AddAccessRule(CreateRule(appContainerSid, writable, isDirectory: true));
        SetAccessControl(() => info.SetAccessControl(security), path);
    }

    private static void AddFileAcl(
        string path,
        SecurityIdentifier appContainerSid,
        bool writable,
        ICollection<SecurityDescriptorBackup> backups)
    {
        var file = new FileInfo(path);
        var fileSecurity = file.GetAccessControl(AccessControlSections.Access);
        backups.Add(SecurityDescriptorBackup.ForFile(path, fileSecurity.GetSecurityDescriptorBinaryForm()));
        fileSecurity.AddAccessRule(CreateRule(appContainerSid, writable, isDirectory: false));
        SetAccessControl(() => file.SetAccessControl(fileSecurity), path);
    }

    private static void SetAccessControl(Action apply, string fullPath)
    {
        try
        {
            apply();
        }
        catch (UnauthorizedAccessException exception)
        {
            throw new WorkerLaunchException($"Unable to grant the AppContainer read/write lease for '{fullPath}'.", exception);
        }
    }

    private static FileSystemAccessRule CreateRule(
        SecurityIdentifier appContainerSid,
        bool writable,
        bool isDirectory)
    {
        var rights = writable ? FileSystemRights.Modify : FileSystemRights.ReadAndExecute;
        var inheritance = isDirectory
            ? InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit
            : InheritanceFlags.None;
        return new FileSystemAccessRule(
            appContainerSid,
            rights | FileSystemRights.Synchronize,
            inheritance,
            PropagationFlags.None,
            AccessControlType.Allow);
    }

    private static bool IsReservedPath(string path)
    {
        var systemDirectory = Path.GetFullPath(Environment.SystemDirectory);
        var windowsRoot = Path.GetFullPath(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
        return string.Equals(path, Path.GetPathRoot(path), StringComparison.OrdinalIgnoreCase) ||
            IsWithin(windowsRoot, path) ||
            IsWithin(systemDirectory, path);
    }

    private static bool IsSystemFile(string path)
    {
        var windowsRoot = Path.GetFullPath(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
        return File.Exists(path) && IsWithin(windowsRoot, path);
    }

    private static bool IsDefaultReadablePath(string path)
    {
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        return (!string.IsNullOrEmpty(programFiles) && IsWithin(programFiles, path)) ||
            (!string.IsNullOrEmpty(programFilesX86) && IsWithin(programFilesX86, path));
    }

    private static bool HasReparsePoint(string path)
        => (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;

    private static bool IsWithin(string root, string path)
    {
        var normalizedRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return path.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase);
    }

    private static void Restore(IEnumerable<SecurityDescriptorBackup> backups)
    {
        foreach (var backup in backups.Reverse())
        {
            try
            {
                backup.Restore();
            }
            catch (IOException)
            {
                // The worker never receives an ACL lease after a failed restore attempt.
            }
            catch (UnauthorizedAccessException)
            {
                // Best effort cleanup cannot replace the host's current ACL policy.
            }
        }
    }

    private sealed class SecurityDescriptorBackup
    {
        private readonly string _path;
        private readonly byte[] _descriptor;
        private readonly bool _directory;

        private SecurityDescriptorBackup(string path, byte[] descriptor, bool directory)
        {
            _path = path;
            _descriptor = descriptor;
            _directory = directory;
        }

        public static SecurityDescriptorBackup ForDirectory(string path, byte[] descriptor)
            => new(path, descriptor, directory: true);

        public static SecurityDescriptorBackup ForFile(string path, byte[] descriptor)
            => new(path, descriptor, directory: false);

        public void Restore()
        {
            if (_directory)
            {
                var security = new DirectorySecurity();
                security.SetSecurityDescriptorBinaryForm(_descriptor);
                new DirectoryInfo(_path).SetAccessControl(security);
            }
            else
            {
                var security = new FileSecurity();
                security.SetSecurityDescriptorBinaryForm(_descriptor);
                new FileInfo(_path).SetAccessControl(security);
            }
        }
    }
}
