using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Security.Principal;

namespace DotBoxD.Isolation;

/// <summary>
/// A private desktop on the host's window station. Windows the worker creates live there, so it
/// cannot draw fake dialogs on, or read windows of, the user's desktop. The desktop DACL grants
/// only the host user, SYSTEM and the worker's package SID.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class WindowsDesktop : IDisposable
{
    private const uint WorkerRights = WindowsSecurityNative.DesktopReadObjects | WindowsSecurityNative.DesktopCreateWindow |
        WindowsSecurityNative.DesktopCreateMenu | WindowsSecurityNative.DesktopWriteObjects;
    private IntPtr _desktop;
    private IntPtr _name;

    private WindowsDesktop(IntPtr desktop, string qualifiedName)
    {
        _desktop = desktop;
        QualifiedName = qualifiedName;
        _name = Marshal.StringToHGlobalUni(qualifiedName);
    }

    /// <summary><c>WindowStation\Desktop</c>, as passed in STARTUPINFO.lpDesktop.</summary>
    public string QualifiedName { get; }

    public IntPtr NamePointer => _name;

    public static WindowsDesktop Create(SecurityIdentifier packageSid)
    {
        var station = WindowStationName();
        var name = "DotBoxD-" + RandomNumberGenerator.GetHexString(16, lowercase: true);
        var user = WindowsIdentity.GetCurrent().User
            ?? throw new WorkerLaunchException("Unable to resolve the host user SID for the worker desktop.");
        var sddl = string.Create(CultureInfo.InvariantCulture,
            $"D:P(A;;GA;;;{user.Value})(A;;GA;;;SY)(A;;0x{WorkerRights:X8};;;{packageSid.Value})");
        if (!WindowsSecurityNative.ConvertStringSecurityDescriptorToSecurityDescriptorW(sddl, 1, out var descriptor, IntPtr.Zero))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Unable to build the worker desktop DACL.");
        }

        try
        {
            var attributes = new WindowsSecurityNative.SecurityAttributes
            {
                length = Marshal.SizeOf<WindowsSecurityNative.SecurityAttributes>(),
                securityDescriptor = descriptor
            };
            var desktop = WindowsSecurityNative.CreateDesktopW(
                name, IntPtr.Zero, IntPtr.Zero, 0, WindowsSecurityNative.GenericAll, ref attributes);
            if (desktop == IntPtr.Zero)
            {
                var error = Marshal.GetLastWin32Error();
                throw new Win32Exception(error, $"Unable to create the worker desktop (Win32 error {error}).");
            }

            return new WindowsDesktop(desktop, station + "\\" + name);
        }
        finally
        {
            WindowsSecurityNative.LocalFree(descriptor);
        }
    }

    public void Dispose()
    {
        if (_name != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(_name);
            _name = IntPtr.Zero;
        }

        if (_desktop != IntPtr.Zero)
        {
            // The desktop object is destroyed once the worker's references are gone too.
            WindowsSecurityNative.CloseDesktop(_desktop);
            _desktop = IntPtr.Zero;
        }
    }

    private static string WindowStationName()
    {
        var station = WindowsSecurityNative.GetProcessWindowStation();
        WindowsSecurityNative.GetUserObjectInformationW(station, WindowsSecurityNative.UoiName, null, 0, out var needed);
        var buffer = new char[Math.Max(needed / sizeof(char), 1)];
        if (station == IntPtr.Zero ||
            !WindowsSecurityNative.GetUserObjectInformationW(
                station, WindowsSecurityNative.UoiName, buffer, (uint)(buffer.Length * sizeof(char)), out _))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Unable to resolve the host window station.");
        }

        return new string(buffer).TrimEnd('\0');
    }
}
