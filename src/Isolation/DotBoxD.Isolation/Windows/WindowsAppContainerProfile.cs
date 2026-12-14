using System.ComponentModel;
using System.Runtime.Versioning;
using System.Security.Principal;
using System.Runtime.InteropServices;
using DotBoxD.Capabilities;

namespace DotBoxD.Isolation;

[SupportedOSPlatform("windows")]
internal sealed class WindowsAppContainerProfile : IDisposable
{
    private const int AlreadyExistsHResult = unchecked((int)0x800700B7);
    private readonly IntPtr _sid;
    private int _disposed;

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
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
            return _sid;
        }
    }

    public static WindowsAppContainerProfile Create(PluginIdentity identity)
    {
        ArgumentNullException.ThrowIfNull(identity);
        var name = "DotBoxD." + Guid.NewGuid().ToString("N");
        var result = WindowsNative.CreateAppContainerProfile(
            name,
            "DotBoxD worker",
            "Isolated DotBoxD plugin worker",
            IntPtr.Zero,
            0,
            out var sid);
        if (result == WindowsNative.ErrorSuccess)
        {
            if (sid == IntPtr.Zero || !WindowsNative.IsValidSid(sid))
            {
                if (sid != IntPtr.Zero)
                {
                    WindowsNative.FreeSid(sid);
                }

                WindowsNative.DeleteAppContainerProfile(name);
                throw new Win32Exception("The AppContainer profile returned an invalid package SID.");
            }

            return CreateCompleted(name, sid);
        }

        if (sid != IntPtr.Zero)
        {
            WindowsNative.FreeSid(sid);
        }

        if (result == AlreadyExistsHResult &&
            WindowsNative.DeriveAppContainerSidFromAppContainerName(name, out sid) == WindowsNative.ErrorSuccess)
        {
            return CreateCompleted(name, sid);
        }

        throw new Win32Exception(result, "Unable to create the worker AppContainer profile.");
    }

    private static WindowsAppContainerProfile CreateCompleted(string name, IntPtr sid)
    {
        try
        {
            var securityIdentifier = new SecurityIdentifier(sid);
            var result = WindowsNative.GetAppContainerFolderPath(securityIdentifier.Value, out var path);
            if (result != WindowsNative.ErrorSuccess || path == IntPtr.Zero || Marshal.PtrToStringUni(path) is not { } folderPath)
            {
                if (path != IntPtr.Zero)
                {
                    Marshal.FreeCoTaskMem(path);
                }

                throw new Win32Exception(result, "Unable to resolve the AppContainer local-data folder.");
            }

            Marshal.FreeCoTaskMem(path);
            Directory.CreateDirectory(folderPath);
            Directory.CreateDirectory(Path.Combine(folderPath, "Temp"));
            Directory.CreateDirectory(Path.Combine(folderPath, "Roaming"));
            return new WindowsAppContainerProfile(name, sid, folderPath);
        }
        catch
        {
            WindowsNative.FreeSid(sid);
            WindowsNative.DeleteAppContainerProfile(name);
            throw;
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        if (_sid != IntPtr.Zero)
        {
            WindowsNative.FreeSid(_sid);
        }

        var result = WindowsNative.DeleteAppContainerProfile(Name);
        if (result != WindowsNative.ErrorSuccess && result != unchecked((int)0x80070490))
        {
            // Profile cleanup is best effort after the worker and its ACL leases are gone.
        }
    }
}
