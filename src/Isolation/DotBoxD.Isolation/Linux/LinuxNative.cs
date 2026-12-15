using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace DotBoxD.Isolation;

/// <summary>The small set of libc calls the Linux launcher needs and .NET does not expose.</summary>
internal static class LinuxNative
{
    private const string Libc = "libc";
    private const long OpenAt2 = 437; // Unified syscall number on x64 and arm64.
    private const int AtFdCwd = -100;
    private const ulong OPath = 0x200000;
    private const ulong OCloexec = 0x80000;
    private const ulong ResolveNoMagicLinks = 0x02;
    private const ulong ResolveNoSymlinks = 0x04;
    internal const int Eloop = 40;
    internal const int Enosys = 38;
    internal const int SigKill = 9;

    internal static bool IsRoot() => geteuid() == 0;

    /// <summary>
    /// Opens an O_PATH descriptor for an absolute path, refusing symbolic links in every component.
    /// The descriptor pins the object, so later renames or link swaps cannot redirect the mount.
    /// </summary>
    internal static SafeFileHandle OpenPathNoSymlinks(string path, out int errno)
    {
        var how = new OpenHow(OPath | OCloexec, 0, ResolveNoSymlinks | ResolveNoMagicLinks);
        var fd = syscall(OpenAt2, AtFdCwd, path, ref how, (nuint)Marshal.SizeOf<OpenHow>());
        errno = fd < 0 ? Marshal.GetLastPInvokeError() : 0;
        return new SafeFileHandle((IntPtr)(fd < 0 ? -1 : fd), ownsHandle: true);
    }

    /// <summary>Duplicates a descriptor without close-on-exec so exactly one child can inherit it.</summary>
    internal static SafeFileHandle DuplicateInheritable(SafeFileHandle handle)
    {
        var fd = dup((int)handle.DangerousGetHandle());
        if (fd < 0)
        {
            throw new WorkerLaunchException("Cannot prepare a worker mount descriptor.");
        }

        return new SafeFileHandle(fd, ownsHandle: true);
    }

    internal static int Kill(int pid, int signal) => kill(pid, signal);

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct OpenHow(ulong Flags, ulong Mode, ulong Resolve);

    [DllImport(Libc)]
    private static extern uint geteuid();

    [DllImport(Libc, SetLastError = true)]
    private static extern int dup(int fd);

    [DllImport(Libc, SetLastError = true)]
    private static extern int kill(int pid, int signal);

    [DllImport(Libc, SetLastError = true, CharSet = CharSet.Ansi, BestFitMapping = false, ThrowOnUnmappableChar = true)]
    private static extern long syscall(long number, int directory, string path, ref OpenHow how, nuint size);
}
