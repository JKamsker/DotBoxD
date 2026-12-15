using System.Runtime.Versioning;
using System.Security.Principal;

namespace DotBoxD.Isolation;

/// <summary>
/// Removes AppContainer entries a worker could leave behind in its writable trees. A worker can
/// create files with an explicit, inheritance-protected DACL naming any package or capability SID
/// (for example ALL APPLICATION PACKAGES). Such entries would survive the lease and give later
/// workers a shared channel, so release removes every explicit package or capability entry that
/// was not present when the lease began and is not another live lease's own grant.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class WindowsLeaseScrubber
{
    private const int ErrorFileNotFound = 2;
    private const int ErrorPathNotFound = 3;

    /// <summary>OS failures that cleanup reports instead of throwing.</summary>
    public static bool IsCleanupFailure(Exception exception)
        => exception is WorkerLaunchException or IOException or UnauthorizedAccessException or
            System.ComponentModel.Win32Exception;

    public static bool IsMissing(int win32Error) => win32Error is ErrorFileNotFound or ErrorPathNotFound;

    /// <summary>Removes the lease's own explicit entry from a granted object.</summary>
    public static void RemoveGrant(WindowsPathHandle handle, SecurityIdentifier sid)
    {
        using var guard = WindowsLeaseOwner.LockPath(handle.CanonicalPath);
        var acl = WindowsDacl.Read(handle.Handle, out var isProtected);
        if (WindowsDacl.RemoveExplicit(acl, candidate => candidate == sid) > 0)
        {
            WindowsDacl.Write(handle.Handle, acl, isProtected);
        }
    }

    /// <summary>Scrubs one writable tree. Failures are appended to <paramref name="errors"/>.</summary>
    public static void ScrubTree(
        string root,
        ISet<(WindowsFileId Id, string Sid)> keep,
        int maxEntries,
        List<string> errors)
    {
        using var guard = WindowsLeaseOwner.LockPath(root);
        ScrubEntry(root, keep, errors);
        try
        {
            if (!WindowsTreeWalker.Walk(root, maxEntries, (path, attributes) =>
                {
                    if ((attributes & FileAttributes.ReparsePoint) == 0)
                    {
                        ScrubEntry(path, keep, errors);
                    }
                }))
            {
                errors.Add($"Stopped scrubbing '{root}' after {maxEntries} entries; remaining entries were not checked.");
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            errors.Add($"Unable to scrub '{root}': {exception.Message}");
        }
    }

    /// <summary>Grants held by other live leases: their own explicit entries must survive.</summary>
    public static HashSet<(WindowsFileId Id, string Sid)> LiveGrants(
        IEnumerable<WindowsLeaseRecord> journals,
        IEnumerable<(WindowsFileId Id, string Sid)> inProcess,
        string excludedProfile)
    {
        var keep = new HashSet<(WindowsFileId, string)>(inProcess);
        foreach (var record in journals)
        {
            if (!string.Equals(record.ProfileName, excludedProfile, StringComparison.OrdinalIgnoreCase) &&
                WindowsLeaseOwner.IsOwnerAlive(record.ProfileName))
            {
                foreach (var grant in record.Grants)
                {
                    keep.Add((grant.Id, record.Sid.Value));
                }
            }
        }

        return keep;
    }

    /// <summary>Explicit package or capability entries that exist before the worker runs.</summary>
    public static IEnumerable<WindowsLeaseBaseline> Baseline(WindowsPathHandle entry)
    {
        var acl = WindowsDacl.Read(entry.Handle, out _);
        return WindowsDacl.ExplicitAppContainerSids(acl)
            .Select(sid => sid.Value)
            .Distinct(StringComparer.Ordinal)
            .Select(sid => new WindowsLeaseBaseline(entry.Id, sid))
            .ToArray();
    }

    private static void ScrubEntry(string path, ISet<(WindowsFileId Id, string Sid)> keep, List<string> errors)
    {
        try
        {
            using var entry = WindowsPathHandle.TryOpen(path, writeDac: false, out var error);
            if (entry is null)
            {
                if (!IsMissing(error))
                {
                    errors.Add($"Unable to inspect '{path}' (Win32 error {error}).");
                }

                return;
            }

            var acl = WindowsDacl.Read(entry.Handle, out var isProtected);
            if (WindowsDacl.RemoveExplicit(acl, sid =>
                    WindowsDacl.IsAppContainerSid(sid) && !keep.Contains((entry.Id, sid.Value))) == 0)
            {
                return;
            }

            using var writable = entry.ReopenForWriteDac();
            WindowsDacl.Write(writable.Handle, acl, isProtected);
        }
        catch (Exception exception) when (IsCleanupFailure(exception))
        {
            errors.Add($"Unable to remove AppContainer entries from '{path}': {exception.Message}");
        }
    }
}
