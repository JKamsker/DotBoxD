using System.Runtime.InteropServices;
using System.Text;
using DotBoxD.Capabilities;
using Microsoft.Win32.SafeHandles;
using Grant = DotBoxD.Capabilities.CapabilityGrant;
using Request = DotBoxD.Capabilities.CapabilityRequest;
using SharedPolicy = DotBoxD.Capabilities.CapabilityPolicy;

namespace DotBoxD.Kernels.Tests.Capabilities;

internal static class StorageLinkTestSupport
{
    /// <summary>
    /// Converts an existing empty directory into a junction in place, the way an attacker with
    /// FILE_WRITE_ATTRIBUTES on the directory can while the broker holds handles to it.
    /// </summary>
    public static void ConvertToJunction(string directory, string target)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException();
        }

        using var handle = CreateFileW(directory, 0x100 /* FILE_WRITE_ATTRIBUTES */, 7, IntPtr.Zero, 3,
            0x02000000 | 0x00200000, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            throw new IOException("Directory could not be opened: " + Marshal.GetLastWin32Error());
        }

        var substitute = Encoding.Unicode.GetBytes(@"\??\" + target);
        var print = Encoding.Unicode.GetBytes(target);
        using var buffer = new MemoryStream();
        using (var writer = new BinaryWriter(buffer, Encoding.Unicode, leaveOpen: true))
        {
            writer.Write(0xA0000003u); // IO_REPARSE_TAG_MOUNT_POINT
            writer.Write((ushort)(8 + substitute.Length + 2 + print.Length + 2));
            writer.Write((ushort)0);
            writer.Write((ushort)0);
            writer.Write((ushort)substitute.Length);
            writer.Write((ushort)(substitute.Length + 2));
            writer.Write((ushort)print.Length);
            writer.Write(substitute);
            writer.Write((ushort)0);
            writer.Write(print);
            writer.Write((ushort)0);
        }

        var bytes = buffer.ToArray();
        if (!DeviceIoControl(handle, 0x000900A4 /* FSCTL_SET_REPARSE_POINT */, bytes, bytes.Length, IntPtr.Zero, 0, out _, IntPtr.Zero))
        {
            throw new IOException("Reparse point could not be set: " + Marshal.GetLastWin32Error());
        }
    }

    /// <summary>Replaces an empty directory by a link to <paramref name="target"/>.</summary>
    public static void ReplaceWithLink(string directory, string target)
    {
        if (OperatingSystem.IsWindows())
        {
            ConvertToJunction(directory, target);
            return;
        }

        Directory.Delete(directory);
        Directory.CreateSymbolicLink(directory, target);
    }

    /// <summary>Creates a new link named <paramref name="link"/> to a directory.</summary>
    public static void CreateDirectoryLink(string link, string target)
    {
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(link);
            ConvertToJunction(link, target);
            return;
        }

        Directory.CreateSymbolicLink(link, target);
    }

    /// <summary>Creates a hard link named <paramref name="link"/> to an existing file.</summary>
    public static void CreateHardLink(string link, string existing)
    {
        var created = OperatingSystem.IsWindows() ? CreateHardLinkW(link, existing, IntPtr.Zero) : UnixLink(existing, link) == 0;
        if (!created)
        {
            throw new IOException("Hard link could not be created: " + Marshal.GetLastPInvokeError());
        }
    }

    public static CapabilityBrokerContext Context(
        string pluginId, string root, CapabilityResourceLimits? limits = null, ICapabilityAuditSink? audit = null,
        DateTimeOffset? expiresAt = null)
    {
        var identity = new PluginIdentity(pluginId, "1");
        Grant[] grants =
        [
            new("file.read", root + "/*", ["read"], expiresAt),
            new("file.write", root + "/*", ["write"], expiresAt)
        ];
        var policy = new SharedPolicy(identity, 1, grants.Select(grant => new Request(grant.Id)), grants);
        return new CapabilityBrokerContext(new CapabilitySession(identity, 1), policy, limits ?? new CapabilityResourceLimits(), audit);
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateHardLinkW(string fileName, string existingFileName, IntPtr security);

    [DllImport("libc", SetLastError = true, EntryPoint = "link")]
    private static extern int UnixLink(string existing, string link);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern SafeFileHandle CreateFileW(
        string fileName, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(
        SafeFileHandle device, uint code, byte[] input, int inputLength, IntPtr output, int outputLength,
        out int returned, IntPtr overlapped);
}
