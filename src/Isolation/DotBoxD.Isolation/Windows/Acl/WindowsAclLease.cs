using System.Collections.Concurrent;
using System.Runtime.Versioning;
using System.Security.Principal;

namespace DotBoxD.Isolation;

/// <summary>
/// Each launch owns only the explicit grants for its newly created package SID. Paths are opened
/// once, validated through the handle and edited through the same handle until release.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class WindowsAclLease
{
    private static readonly ConcurrentDictionary<WindowsAclLease, byte> Active = new();
    private readonly SecurityIdentifier _sid;
    private readonly WindowsLeaseContext _context;
    private readonly List<(WindowsPathHandle Handle, bool Writable)> _granted = [];
    private readonly List<WindowsLeaseBaseline> _baseline = [];

    private WindowsAclLease(SecurityIdentifier sid, WindowsLeaseContext context)
    {
        _sid = sid;
        _context = context;
    }

    public static WindowsAclLease Create(IsolationProfile profile, SecurityIdentifier sid, WindowsLeaseContext context)
    {
        var lease = new WindowsAclLease(sid, context);
        Active.TryAdd(lease, 0);
        try
        {
            foreach (var path in profile.ReadPaths)
                lease.AddPath(path, writable: false);
            foreach (var path in profile.WritePaths)
                lease.AddPath(path, writable: true);
            return lease;
        }
        catch (Exception exception)
        {
            var errors = lease.Release();
            if (errors.Count > 0)
            {
                throw new AggregateException("Granting failed and the partial lease could not be removed.",
                    [exception, .. errors.Select(error => new WorkerLaunchException(error))]);
            }

            throw;
        }
    }

    /// <summary>Removes this lease's grants and scrubs its writable trees. Never throws.</summary>
    public List<string> Release()
    {
        var errors = new List<string>();
        if (!Active.TryRemove(this, out _) && _granted.Count == 0)
        {
            return errors;
        }

        for (var index = _granted.Count - 1; index >= 0; index--)
        {
            try
            {
                WindowsLeaseScrubber.RemoveGrant(_granted[index].Handle, _sid);
            }
            catch (Exception exception) when (WindowsLeaseScrubber.IsCleanupFailure(exception))
            {
                errors.Add($"Unable to remove the grant on '{_granted[index].Handle.CanonicalPath}': {exception.Message}");
            }
        }

        if (_granted.Any(entry => entry.Writable))
        {
            var keep = WindowsLeaseScrubber.LiveGrants(
                WindowsLeaseJournal.ReadAll(_context.StateDirectory), InProcessGrants(), _context.ProfileName);
            foreach (var baseline in _baseline)
            {
                keep.Add((baseline.Id, baseline.Sid));
            }

            foreach (var (handle, _) in _granted.Where(entry => entry.Writable && entry.Handle.IsDirectory))
            {
                WindowsLeaseScrubber.ScrubTree(handle.CanonicalPath, keep, _context.Options.MaxTreeEntries, errors);
            }
        }

        foreach (var (handle, _) in _granted)
        {
            handle.Dispose();
        }

        lock (_granted)
        {
            _granted.Clear();
        }

        return errors;
    }

    internal static List<(WindowsFileId Id, string Sid)> InProcessGrants()
    {
        var grants = new List<(WindowsFileId Id, string Sid)>();
        foreach (var lease in Active.Keys)
        {
            lock (lease._granted)
            {
                grants.AddRange(lease._granted.Select(entry => (entry.Handle.Id, lease._sid.Value)));
            }
        }

        return grants;
    }

    private void AddPath(string path, bool writable)
    {
        var handle = WindowsPathHandle.OpenValidated(path, writeDac: false);
        try
        {
            if (_context.ProtectedPaths.IsProtected(handle.CanonicalPath))
            {
                RequireBaselineAccess(handle, writable);
                handle.Dispose();
                return;
            }

            if (handle.LinkCount > 1)
                throw new WorkerLaunchException($"Granted file '{handle.CanonicalPath}' has multiple hard links.");
            if (handle.IsDirectory)
                ScanTree(handle, writable);
            else if (writable)
                RecordBaseline(handle);

            var writableHandle = handle.ReopenForWriteDac();
            handle.Dispose();
            handle = writableHandle;
            var rights = writable ? WindowsDacl.Modify : WindowsDacl.ReadAndExecute;
            using (WindowsLeaseOwner.LockPath(handle.CanonicalPath))
            {
                var acl = WindowsDacl.Read(handle.Handle, out var isProtected);
                WindowsDacl.AddAllow(acl, _sid, rights, handle.IsDirectory);
                // Record before writing, so a crash after the write is still undone by cleanup.
                _context.Journal.RecordGrant(new WindowsLeaseGrant(writable, handle.Id, handle.CanonicalPath));
                lock (_granted)
                {
                    _granted.Add((handle, writable));
                }

                WindowsDacl.Write(handle.Handle, acl, isProtected);
            }
        }
        catch
        {
            if (!_granted.Exists(entry => ReferenceEquals(entry.Handle, handle)))
            {
                handle.Dispose();
            }

            throw;
        }
    }

    /// <summary>
    /// The backend never edits ACLs in protected locations. A protected file may still be listed
    /// when the worker's token can already read it (ALL RESTRICTED APPLICATION PACKAGES, or ALL
    /// APPLICATION PACKAGES for a standard AppContainer). Protected directories are rejected: their
    /// descendants cannot be verified and listing them would overstate what the worker can read.
    /// </summary>
    private void RequireBaselineAccess(WindowsPathHandle handle, bool writable)
    {
        if (writable)
        {
            throw new WorkerLaunchException(
                $"Cannot grant write access to the protected location '{handle.CanonicalPath}'.");
        }

        var acl = WindowsDacl.Read(handle.Handle, out _);
        var readable = !handle.IsDirectory &&
            (WindowsDacl.Grants(acl, WindowsDacl.AllRestrictedApplicationPackages, WindowsDacl.ReadAndExecute) ||
             (!_context.Options.UseLessPrivilegedAppContainer &&
              WindowsDacl.Grants(acl, WindowsDacl.AllApplicationPackages, WindowsDacl.ReadAndExecute)));
        if (!readable)
        {
            var reason = handle.IsDirectory
                ? "is a directory in a protected location"
                : _context.Options.UseLessPrivilegedAppContainer
                    ? "is in a protected location and is not readable by Less Privileged AppContainer workers"
                    : "is in a protected location and is not readable by AppContainer workers";
            throw new WorkerLaunchException(
                $"'{handle.CanonicalPath}' {reason}, and the backend never edits ACLs there. Deploy the worker " +
                "and its runtime into a host-owned directory and grant that instead (for .NET: dotnet.exe, " +
                @"host\fxr and shared\Microsoft.NETCore.App\<version>, or a self-contained publish).");
        }
    }

    private void ScanTree(WindowsPathHandle root, bool writable)
    {
        if (writable)
            RecordBaseline(root);
        bool complete;
        try
        {
            complete = WindowsTreeWalker.Walk(root.CanonicalPath, _context.Options.MaxTreeEntries, (path, attributes) =>
                VerifyEntry(root, path, attributes, writable));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new WorkerLaunchException($"Unable to inspect the granted tree '{root.CanonicalPath}'.", exception);
        }

        if (!complete)
        {
            throw new WorkerLaunchException(
                $"Granted tree '{root.CanonicalPath}' has more than {_context.Options.MaxTreeEntries} entries.");
        }
    }

    private void VerifyEntry(WindowsPathHandle root, string path, FileAttributes attributes, bool writable)
    {
        if ((attributes & FileAttributes.ReparsePoint) != 0)
        {
            throw new WorkerLaunchException(
                $"Granted tree '{root.CanonicalPath}' contains the reparse point '{path}'. Remove links from granted trees.");
        }

        using var entry = WindowsPathHandle.TryOpen(path, writeDac: false, out var error)
            ?? throw new WorkerLaunchException($"Unable to inspect '{path}' in a granted tree (Win32 error {error}).");
        if (entry.IsReparsePoint || (!entry.IsDirectory && entry.LinkCount > 1))
        {
            throw new WorkerLaunchException(
                $"Granted tree '{root.CanonicalPath}' contains a link at '{path}'. Remove links from granted trees.");
        }

        if (writable)
            RecordBaseline(entry);
    }

    private void RecordBaseline(WindowsPathHandle entry)
    {
        foreach (var baseline in WindowsLeaseScrubber.Baseline(entry))
        {
            _context.Journal.RecordBaseline(baseline);
            _baseline.Add(baseline);
        }
    }
}
