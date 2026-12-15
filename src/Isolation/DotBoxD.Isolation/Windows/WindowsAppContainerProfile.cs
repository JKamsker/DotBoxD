using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;

namespace DotBoxD.Isolation;

[SupportedOSPlatform("windows")]
internal sealed class WindowsAppContainerProfile : IDisposable
{
    // HRESULT_FROM_WIN32(ERROR_NOT_FOUND) and HRESULT_FROM_WIN32(ERROR_FILE_NOT_FOUND).
    private const int NotFound = unchecked((int)0x80070490);
    private const int FileNotFound = unchecked((int)0x80070002);
    private const int SharingViolation = unchecked((int)0x80070020);
    private readonly IntPtr _sid;
    private int _released;

    private WindowsAppContainerProfile(string name, IntPtr sid, string folderPath)
    {
        Name = name;
        _sid = sid;
        Sid = new SecurityIdentifier(sid);
        FolderPath = folderPath;
    }

    public string Name { get; }

    public SecurityIdentifier Sid { get; }

    public string FolderPath { get; }

    public IntPtr SidPointer
    {
        get
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _released) != 0, this);
            return _sid;
        }
    }

    /// <summary>The package SID Windows derives for a profile name, available before creation.</summary>
    public static SecurityIdentifier DeriveSid(string name)
    {
        var result = WindowsNative.DeriveAppContainerSidFromAppContainerName(name, out var sid);
        if (result != WindowsNative.ErrorSuccess || sid == IntPtr.Zero)
        {
            throw new WorkerLaunchException(
                $"Unable to derive the AppContainer package SID ({Describe(result)}).", Marshal.GetExceptionForHR(result));
        }

        try
        {
            return new SecurityIdentifier(sid);
        }
        finally
        {
            WindowsNative.FreeSid(sid);
        }
    }

    public static WindowsAppContainerProfile Create(string name)
    {
        var result = WindowsNative.CreateAppContainerProfile(
            name,
            "DotBoxD worker",
            "Isolated DotBoxD plugin worker",
            IntPtr.Zero,
            0,
            out var sid);
        if (result != WindowsNative.ErrorSuccess)
        {
            if (sid != IntPtr.Zero)
            {
                WindowsNative.FreeSid(sid);
            }

            throw new WorkerLaunchException(
                $"Unable to create the worker AppContainer profile ({Describe(result)}).", Marshal.GetExceptionForHR(result));
        }

        try
        {
            if (sid == IntPtr.Zero || !WindowsNative.IsValidSid(sid))
            {
                throw new WorkerLaunchException("The AppContainer profile returned an invalid package SID.");
            }

            return new WindowsAppContainerProfile(name, sid, PrepareFolder(new SecurityIdentifier(sid)));
        }
        catch
        {
            if (sid != IntPtr.Zero)
            {
                WindowsNative.FreeSid(sid);
            }

            WindowsNative.DeleteAppContainerProfile(name);
            throw;
        }
    }

    /// <summary>Deletes a profile by name. Returns an error description, or null on success.</summary>
    public static string? Delete(string name)
    {
        var result = WindowsNative.DeleteAppContainerProfile(name);
        // A just-terminated worker's files can stay open briefly while the process object runs down.
        for (var attempt = 0; attempt < 20 && result == SharingViolation; attempt++)
        {
            Thread.Sleep(50);
            result = WindowsNative.DeleteAppContainerProfile(name);
        }

        return result is WindowsNative.ErrorSuccess or NotFound or FileNotFound
            ? null
            : $"Unable to delete the AppContainer profile '{name}' ({Describe(result)}).";
    }

    /// <summary>Frees the SID and deletes the profile. Returns an error description, or null.</summary>
    public string? Release()
    {
        if (Interlocked.Exchange(ref _released, 1) != 0)
        {
            return null;
        }

        WindowsNative.FreeSid(_sid);
        return Delete(Name);
    }

    public void Dispose() => Release();

    private static string PrepareFolder(SecurityIdentifier sid)
    {
        var result = WindowsNative.GetAppContainerFolderPath(sid.Value, out var path);
        try
        {
            if (result != WindowsNative.ErrorSuccess || path == IntPtr.Zero || Marshal.PtrToStringUni(path) is not { } folderPath)
            {
                throw new WorkerLaunchException(
                    $"Unable to resolve the AppContainer local-data folder ({Describe(result)}).",
                    Marshal.GetExceptionForHR(result));
            }

            Directory.CreateDirectory(folderPath);
            Directory.CreateDirectory(Path.Combine(folderPath, "Temp"));
            Directory.CreateDirectory(Path.Combine(folderPath, "Roaming"));
            return folderPath;
        }
        finally
        {
            if (path != IntPtr.Zero)
            {
                Marshal.FreeCoTaskMem(path);
            }
        }
    }

    private static string Describe(int hresult)
        => $"HRESULT 0x{hresult:X8}: {Marshal.GetExceptionForHR(hresult)?.Message ?? "unknown error"}";
}
