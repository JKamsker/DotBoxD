using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace DotBoxD.Isolation;

/// <summary>Reads and writes file DACLs through an already validated handle.</summary>
[SupportedOSPlatform("windows")]
internal static class WindowsDacl
{
    internal const int ReadAndExecute = 0x001200A9;
    internal const int Modify = 0x001301BF;
    private const int GenericRead = unchecked((int)0x80000000);
    private const int GenericWrite = 0x40000000;
    private const int GenericExecute = 0x20000000;
    private const int GenericAll = 0x10000000;

    /// <summary>ALL APPLICATION PACKAGES: every standard AppContainer, but not LPAC tokens.</summary>
    internal static readonly SecurityIdentifier AllApplicationPackages = new("S-1-15-2-1");

    /// <summary>ALL RESTRICTED APPLICATION PACKAGES: every AppContainer including LPAC tokens.</summary>
    internal static readonly SecurityIdentifier AllRestrictedApplicationPackages = new("S-1-15-2-2");

    public static RawAcl Read(SafeFileHandle handle, out bool isProtected)
    {
        var result = WindowsSecurityNative.GetSecurityInfo(
            handle,
            WindowsSecurityNative.SeFileObject,
            WindowsSecurityNative.DaclSecurityInformation,
            IntPtr.Zero,
            IntPtr.Zero,
            IntPtr.Zero,
            IntPtr.Zero,
            out var descriptor);
        if (result != WindowsNative.ErrorSuccess)
        {
            throw new WorkerLaunchException($"Unable to read the DACL of a granted path (Win32 error {result}).");
        }

        try
        {
            var bytes = new byte[WindowsSecurityNative.GetSecurityDescriptorLength(descriptor)];
            Marshal.Copy(descriptor, bytes, 0, bytes.Length);
            var raw = new RawSecurityDescriptor(bytes, 0);
            isProtected = (raw.ControlFlags & ControlFlags.DiscretionaryAclProtected) != 0;
            return raw.DiscretionaryAcl
                ?? throw new WorkerLaunchException("Windows isolation refuses paths with a NULL DACL.");
        }
        finally
        {
            WindowsSecurityNative.LocalFree(descriptor);
        }
    }

    public static void Write(SafeFileHandle handle, RawAcl acl, bool isProtected)
    {
        var bytes = new byte[acl.BinaryLength];
        acl.GetBinaryForm(bytes, 0);
        var information = WindowsSecurityNative.DaclSecurityInformation | (isProtected
            ? WindowsSecurityNative.ProtectedDaclSecurityInformation
            : WindowsSecurityNative.UnprotectedDaclSecurityInformation);
        var result = WindowsSecurityNative.SetSecurityInfo(
            handle, WindowsSecurityNative.SeFileObject, information, IntPtr.Zero, IntPtr.Zero, bytes, IntPtr.Zero);
        if (result != WindowsNative.ErrorSuccess)
        {
            throw new WorkerLaunchException($"Unable to write the DACL of a granted path (Win32 error {result}).");
        }
    }

    /// <summary>Adds an explicit allow entry in canonical order (after explicit denies).</summary>
    public static void AddAllow(RawAcl acl, SecurityIdentifier sid, int accessMask, bool container)
    {
        var flags = container ? AceFlags.ContainerInherit | AceFlags.ObjectInherit : AceFlags.None;
        var index = 0;
        while (index < acl.Count && acl[index] is { IsInherited: false } ace &&
               ace.AceType is AceType.AccessDenied or AceType.AccessDeniedObject)
        {
            index++;
        }

        acl.InsertAce(index, new CommonAce(flags, AceQualifier.AccessAllowed, accessMask, sid, false, null));
    }

    /// <summary>Removes explicit (non-inherited) entries whose SID matches.</summary>
    public static int RemoveExplicit(RawAcl acl, Func<SecurityIdentifier, bool> match)
    {
        var removed = 0;
        for (var index = acl.Count - 1; index >= 0; index--)
        {
            if (acl[index] is KnownAce { IsInherited: false } ace && match(ace.SecurityIdentifier))
            {
                acl.RemoveAce(index);
                removed++;
            }
        }

        return removed;
    }

    /// <summary>Lists explicit entries that name an AppContainer package or capability SID.</summary>
    public static IEnumerable<SecurityIdentifier> ExplicitAppContainerSids(RawAcl acl)
    {
        for (var index = 0; index < acl.Count; index++)
        {
            if (acl[index] is KnownAce { IsInherited: false } ace && IsAppContainerSid(ace.SecurityIdentifier))
            {
                yield return ace.SecurityIdentifier;
            }
        }
    }

    /// <summary>Package (S-1-15-2-*) and capability (S-1-15-3-*) SIDs.</summary>
    public static bool IsAppContainerSid(SecurityIdentifier sid)
        => sid.Value.StartsWith("S-1-15-2-", StringComparison.Ordinal) ||
           sid.Value.StartsWith("S-1-15-3-", StringComparison.Ordinal);

    /// <summary>True when an effective allow entry covers <paramref name="accessMask"/> and no deny overlaps it.</summary>
    public static bool Grants(RawAcl acl, SecurityIdentifier sid, int accessMask)
    {
        var allowed = 0;
        for (var index = 0; index < acl.Count; index++)
        {
            if (acl[index] is not CommonAce ace || (ace.AceFlags & AceFlags.InheritOnly) != 0 ||
                ace.SecurityIdentifier != sid)
            {
                continue;
            }

            var mask = MapGeneric(ace.AccessMask);
            if (ace.AceQualifier == AceQualifier.AccessDenied && (mask & accessMask) != 0)
            {
                return false;
            }

            if (ace.AceQualifier == AceQualifier.AccessAllowed)
            {
                allowed |= mask;
            }
        }

        return (allowed & accessMask) == accessMask;
    }

    private static int MapGeneric(int mask)
    {
        if ((mask & GenericAll) != 0)
            mask |= 0x001F01FF;
        if ((mask & GenericRead) != 0)
            mask |= 0x00120089;
        if ((mask & GenericWrite) != 0)
            mask |= 0x00120116;
        if ((mask & GenericExecute) != 0)
            mask |= 0x001200A0;
        return mask;
    }
}
