namespace DotBoxD.Isolation;

/// <summary>
/// Which DACL entries a zero <see cref="IsolationProfile.MaxScratchBytes"/> cuts in a Windows worker's AppContainer
/// data folder, and to what. Plain arithmetic on SID strings and masks, so it is testable on any OS.
/// </summary>
internal static class WindowsScratchAccess
{
    /// <summary>What an AppContainer SID keeps: read, list, traverse and execute; no write, delete or permission change.</summary>
    internal const int Allowed = WindowsFileRights.ReadAndExecute;

    /// <summary>
    /// SIDs through which an AppContainer token can be granted file access: package SIDs (S-1-15-2-*, which include
    /// ALL APPLICATION PACKAGES and ALL RESTRICTED APPLICATION PACKAGES) and capability SIDs (S-1-15-3-*). An
    /// AppContainer gets only what the entries for these SIDs allow, whatever its user and groups may do.
    /// </summary>
    public static bool IsWorkerSid(string sid)
    {
        ArgumentNullException.ThrowIfNull(sid);
        return sid.StartsWith("S-1-15-2-", StringComparison.OrdinalIgnoreCase) ||
            sid.StartsWith("S-1-15-3-", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The rights an allow entry keeps: at most <see cref="Allowed"/> for a worker SID, all of them for anyone else.</summary>
    public static int RestrictAllow(string sid, int mask)
        => IsWorkerSid(sid) ? WindowsFileRights.MapGeneric(mask) & Allowed : mask;

    /// <summary>True when an allow entry grants a worker SID nothing beyond <see cref="Allowed"/>.</summary>
    public static bool IsWithin(string sid, int mask)
        => !IsWorkerSid(sid) || (WindowsFileRights.MapGeneric(mask) & ~Allowed) == 0;
}
