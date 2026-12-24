using System.Runtime.Versioning;
using System.Security.AccessControl;

namespace DotBoxD.Isolation;

/// <summary>
/// Applies <see cref="IsolationProfile.MaxScratchBytes"/> to a worker's AppContainer data folder, the only storage
/// a fresh Less Privileged AppContainer can write besides the profile's granted paths. Windows creates the folder
/// (<c>%LOCALAPPDATA%\Packages\&lt;profile&gt;\AC</c>) with full control for the package SID, and the worker's
/// <c>TEMP</c>, <c>LOCALAPPDATA</c> and <c>APPDATA</c> point into it. For a cap of 0, every entry in the profile's
/// package folder gets a protected DACL in which entries for AppContainer SIDs allow at most read and execute,
/// before the worker starts. Each DACL is read back and checked; anything unexpected fails the launch.
/// </summary>
/// <remarks>
/// Only 0 is supported (<see cref="WindowsLaunchValidation"/> refuses a positive cap). A positive cap would need
/// the worker to create files, and Windows grants a file's creator whatever access it asked for, whatever the new
/// file's DACL says, including DELETE. A worker could then delete a file it holds open with POSIX semantics, which
/// removes the name at once but keeps the data until the handle closes, and grow it where no measurement of the
/// folder sees it. NTFS quotas count per owner SID across a volume (a worker's files belong to the host's user),
/// and size-limited volumes need administrator rights, so nothing the host can use bounds a positive cap.
/// </remarks>
[SupportedOSPlatform("windows")]
internal static class WindowsScratchFolder
{
    /// <summary>Restricts the folder as the profile asks, before any worker code runs.</summary>
    public static void Apply(IsolationProfile profile, WindowsAppContainerProfile appContainer, int maxEntries)
    {
        switch (ScratchLimit.Mode(profile.MaxScratchBytes))
        {
            case ScratchMode.Default:
                return;
            case ScratchMode.ReadOnly:
                Restrict(PackageFolder(appContainer), maxEntries);
                return;
            default:
                throw new WorkerIsolationUnavailableException(WindowsLaunchValidation.PositiveScratchCapMessage);
        }
    }

    /// <summary>
    /// The profile's package folder, the parent of its AC folder. Restricting the whole package folder covers a
    /// grant Windows placed on it rather than on AC. Any other layout fails closed.
    /// </summary>
    private static string PackageFolder(WindowsAppContainerProfile appContainer)
    {
        var folder = Path.TrimEndingDirectorySeparator(appContainer.FolderPath);
        var root = Path.GetDirectoryName(folder);
        if (root is null || !string.Equals(Path.GetFileName(folder), "AC", StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(Path.GetFileName(root), appContainer.Name, StringComparison.OrdinalIgnoreCase))
        {
            throw new WorkerLaunchException(
                $"The AppContainer data folder '{folder}' is not where Windows normally puts it, so it cannot be made read-only.");
        }

        return root;
    }

    private static void Restrict(string root, int maxEntries)
    {
        // Parents first: writing a DACL propagates its inheritable entries to the children visited next.
        RestrictEntry(root);
        var complete = WindowsTreeWalker.Walk(root, maxEntries, (path, attributes) =>
        {
            if ((attributes & FileAttributes.ReparsePoint) != 0)
            {
                throw new WorkerLaunchException($"The AppContainer data folder contains the reparse point '{path}'.");
            }

            RestrictEntry(path);
        });
        if (!complete)
        {
            throw new WorkerLaunchException($"The AppContainer data folder '{root}' has more than {maxEntries} entries.");
        }
    }

    private static void RestrictEntry(string path)
    {
        using var handle = WindowsPathHandle.TryOpen(path, writeDac: true, out var error)
            ?? throw new WorkerLaunchException(
                $"Unable to open '{path}' in the AppContainer data folder to make it read-only (Win32 error {error}).");
        if (handle.IsReparsePoint)
        {
            throw new WorkerLaunchException($"The AppContainer data folder contains the reparse point '{path}'.");
        }

        WindowsDacl.Write(handle.Handle, Restricted(WindowsDacl.Read(handle.Handle, out _)), isProtected: true);
        if (!IsRestricted(WindowsDacl.Read(handle.Handle, out var isProtected)) || !isProtected)
        {
            throw new WorkerLaunchException($"The DACL of '{path}' still lets the worker write to its data folder.");
        }
    }

    /// <summary>
    /// The same entries in the same order, made explicit (the DACL is written protected), with the allow entries
    /// of AppContainer SIDs cut to read and execute. Entries for the host's user, SYSTEM and administrators are kept,
    /// so the host can still delete the profile.
    /// </summary>
    private static RawAcl Restricted(RawAcl acl)
    {
        var result = new RawAcl(acl.Revision, acl.Count);
        for (var index = 0; index < acl.Count; index++)
        {
            var entry = acl[index].Copy();
            entry.AceFlags &= ~AceFlags.Inherited;
            if (entry is CommonAce { AceQualifier: AceQualifier.AccessAllowed } allow)
            {
                allow.AccessMask = WindowsScratchAccess.RestrictAllow(allow.SecurityIdentifier.Value, allow.AccessMask);
                if (allow.AccessMask == 0)
                {
                    continue;
                }
            }
            else if (MayGrantWorker(entry))
            {
                throw new WorkerLaunchException("The AppContainer data folder holds an allow entry of an unsupported kind.");
            }

            result.InsertAce(result.Count, entry);
        }

        return result;
    }

    private static bool IsRestricted(RawAcl acl)
    {
        for (var index = 0; index < acl.Count; index++)
        {
            var entry = acl[index];
            if (entry is CommonAce { AceQualifier: AceQualifier.AccessAllowed } allow
                    ? !WindowsScratchAccess.IsWithin(allow.SecurityIdentifier.Value, allow.AccessMask)
                    : MayGrantWorker(entry))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>A non-deny entry other than a plain allow (object, callback or unknown) that names a worker SID, or might.</summary>
    private static bool MayGrantWorker(GenericAce entry) => entry switch
    {
        QualifiedAce qualified => qualified.AceQualifier != AceQualifier.AccessDenied &&
            WindowsScratchAccess.IsWorkerSid(qualified.SecurityIdentifier.Value),
        _ => true,
    };
}
