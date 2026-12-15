using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;

namespace DotBoxD.Isolation;

/// <summary>
/// Encodes the owning host process into each AppContainer profile name
/// (<c>DotBoxD.&lt;pid&gt;.&lt;creation filetime&gt;.&lt;random&gt;</c>) so orphan cleanup can tell a crashed
/// host's profile from a live one without trusting worker-writable state.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class WindowsLeaseOwner
{
    internal const string ProfilePrefix = "DotBoxD.";
    private static readonly Lazy<long> CurrentStart = new(() => StartTime(Environment.ProcessId) ?? 0);
    // Windows stores AppContainer monikers lowercased, so names compare case-insensitively.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte> LiveProfiles = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Creates a name owned by this process and marks it live until <see cref="ReleaseProfileName"/>.</summary>
    public static string NewProfileName()
    {
        var name = string.Create(CultureInfo.InvariantCulture,
            $"{ProfilePrefix}{Environment.ProcessId:x}.{CurrentStart.Value:x}.{RandomNumberGenerator.GetHexString(16, lowercase: true)}");
        LiveProfiles.TryAdd(name, 0);
        return name;
    }

    /// <summary>After release (successful or not) the profile becomes eligible for orphan cleanup.</summary>
    public static void ReleaseProfileName(string name) => LiveProfiles.TryRemove(name, out _);

    /// <summary>True when the encoded owner is still running, or when liveness cannot be proven false.</summary>
    public static bool IsOwnerAlive(string profileName)
    {
        if (!TryParse(profileName, out var processId, out var start))
        {
            // Names from the earlier preview carry no owner; those hosts never cleaned up after a crash.
            return false;
        }

        if (processId == Environment.ProcessId && start == CurrentStart.Value)
        {
            return LiveProfiles.ContainsKey(profileName);
        }

        var actual = StartTime(processId, out var accessDenied);
        return accessDenied || actual == start;
    }

    /// <summary>Session-local mutex that serializes DACL read-modify-write for one canonical path.</summary>
    public static IDisposable LockPath(string canonicalPath)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(canonicalPath.ToUpperInvariant()));
        var mutex = new Mutex(false, @"Local\DotBoxD.Acl." + Convert.ToHexString(hash, 0, 16));
        try
        {
            if (!mutex.WaitOne(TimeSpan.FromSeconds(60)))
            {
                throw new WorkerLaunchException($"Timed out waiting for the ACL lock of '{canonicalPath}'.");
            }
        }
        catch (AbandonedMutexException)
        {
            // A previous holder died mid-update. Each DACL write is atomic, so continue.
        }
        catch
        {
            mutex.Dispose();
            throw;
        }

        return new Releaser(mutex);
    }

    private static bool TryParse(string profileName, out int processId, out long start)
    {
        processId = 0;
        start = 0;
        if (!profileName.StartsWith(ProfilePrefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var parts = profileName[ProfilePrefix.Length..].Split('.');
        return parts.Length == 3 &&
            int.TryParse(parts[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out processId) &&
            long.TryParse(parts[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out start);
    }

    private static long? StartTime(int processId) => StartTime(processId, out _);

    private static long? StartTime(int processId, out bool accessDenied)
    {
        accessDenied = false;
        using var process = WindowsSecurityNative.OpenProcess(
            WindowsSecurityNative.ProcessQueryLimitedInformation, false, processId);
        if (process.IsInvalid)
        {
            accessDenied = Marshal.GetLastWin32Error() != WindowsSecurityNative.ErrorInvalidParameter;
            return null;
        }

        const uint stillActive = 259;
        return WindowsSecurityNative.GetProcessTimes(process, out var creation, out _, out _, out _) &&
            WindowsSecurityNative.GetExitCodeProcess(process, out var exitCode) && exitCode == stillActive
            ? creation
            : null;
    }

    private sealed class Releaser(Mutex mutex) : IDisposable
    {
        public void Dispose()
        {
            mutex.ReleaseMutex();
            mutex.Dispose();
        }
    }
}
