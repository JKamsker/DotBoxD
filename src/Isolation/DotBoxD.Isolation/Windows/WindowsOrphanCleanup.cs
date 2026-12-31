using System.Runtime.Versioning;
using Microsoft.Win32;

namespace DotBoxD.Isolation;

/// <summary>Outcome of <see cref="WindowsAppContainerBackend.RemoveOrphanedResources"/>.</summary>
/// <param name="RemovedLeases">Journaled leases whose grants, scrub and profile were fully undone.</param>
/// <param name="RemovedProfiles">DotBoxD AppContainer profiles deleted, with or without a journal.</param>
/// <param name="Errors">Steps that failed. Their journals are kept so a later run can retry.</param>
public sealed record WindowsOrphanCleanupResult(int RemovedLeases, int RemovedProfiles, IReadOnlyList<string> Errors);

[SupportedOSPlatform("windows")]
internal static class WindowsOrphanCleanup
{
    private const string MappingsKey =
        @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppContainer\Mappings";

    public static WindowsOrphanCleanupResult Run(WindowsAppContainerOptions options)
    {
        var errors = new List<string>();
        var removedLeases = 0;
        var removedProfiles = 0;
        IReadOnlyList<WindowsLeaseRecord> journals;
        try
        {
            journals = WindowsLeaseJournal.ReadAll(options.EffectiveStateDirectory);
        }
        catch (Exception exception) when (WindowsLeaseScrubber.IsCleanupFailure(exception))
        {
            errors.Add($"Unable to enumerate lease journals in '{options.EffectiveStateDirectory}': {exception.Message}");
            return new WindowsOrphanCleanupResult(0, 0, errors);
        }

        var remaining = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var record in journals)
        {
            if (WindowsLeaseOwner.IsOwnerAlive(record.ProfileName))
            {
                remaining.Add(record.ProfileName);
                continue;
            }

            var leaseErrors = Undo(record, journals, options);
            if (leaseErrors.Count == 0)
            {
                WindowsLeaseJournal.Delete(record);
                removedLeases++;
                removedProfiles++;
            }
            else
            {
                remaining.Add(record.ProfileName);
                errors.AddRange(leaseErrors);
            }
        }

        foreach (var name in RegisteredProfiles())
        {
            if (remaining.Contains(name) || WindowsLeaseOwner.IsOwnerAlive(name))
            {
                continue;
            }

            if (WindowsAppContainerProfile.Delete(name) is { } error)
                errors.Add(error);
            else
                removedProfiles++;
        }

        return new WindowsOrphanCleanupResult(removedLeases, removedProfiles, errors);
    }

    private static List<string> Undo(
        WindowsLeaseRecord record,
        IReadOnlyList<WindowsLeaseRecord> journals,
        WindowsAppContainerOptions options)
    {
        var errors = new List<string>();
        var scrub = new List<string>();
        foreach (var grant in record.Grants)
        {
            if (UndoGrant(record, grant, errors) is { } writableRoot)
                scrub.Add(writableRoot);
        }

        if (scrub.Count > 0)
        {
            var keep = WindowsLeaseScrubber.LiveGrants(journals, WindowsAclLease.InProcessGrants(), record.ProfileName);
            foreach (var baseline in record.Baseline)
                keep.Add((baseline.Id, baseline.Sid));
            foreach (var root in scrub)
                WindowsLeaseScrubber.ScrubTree(root, keep, options.MaxTreeEntries, errors);
        }

        if (WindowsAppContainerProfile.Delete(record.ProfileName) is { } profileError)
            errors.Add(profileError);
        return errors;
    }

    /// <summary>Removes one journaled grant. Returns the canonical root when it still needs a scrub.</summary>
    private static string? UndoGrant(WindowsLeaseRecord record, WindowsLeaseGrant grant, List<string> errors)
    {
        try
        {
            using var handle = WindowsPathHandle.TryOpen(grant.Path, writeDac: false, out var error);
            if (handle is null)
            {
                if (!WindowsLeaseScrubber.IsMissing(error))
                    errors.Add($"Unable to open '{grant.Path}' to remove an orphaned grant (Win32 error {error}).");
                return null;
            }

            if (handle.Id != grant.Id || handle.IsReparsePoint)
            {
                errors.Add($"'{grant.Path}' is no longer the object that was granted; its ACL was not changed.");
                return null;
            }

            using (var writable = handle.ReopenForWriteDac())
            {
                WindowsLeaseScrubber.RemoveGrant(writable, record.Sid);
            }

            return grant.Writable && handle.IsDirectory ? handle.CanonicalPath : null;
        }
        catch (Exception exception) when (WindowsLeaseScrubber.IsCleanupFailure(exception))
        {
            errors.Add($"Unable to remove the orphaned grant on '{grant.Path}': {exception.Message}");
            return null;
        }
    }

    private static List<string> RegisteredProfiles()
    {
        var names = new List<string>();
        using var mappings = Registry.CurrentUser.OpenSubKey(MappingsKey);
        if (mappings is null)
        {
            return names;
        }

        foreach (var sid in mappings.GetSubKeyNames())
        {
            using var mapping = mappings.OpenSubKey(sid);
            if (mapping?.GetValue("Moniker") is string moniker &&
                moniker.StartsWith(WindowsLeaseOwner.ProfilePrefix, StringComparison.OrdinalIgnoreCase))
            {
                names.Add(moniker);
            }
        }

        return names;
    }
}
