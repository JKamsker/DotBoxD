using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace DotBoxD.Isolation;

/// <summary>Resolves links in the longest existing prefix of a path and compares paths by containment.</summary>
internal static class CanonicalPath
{
    private static readonly StringComparison Comparison = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
        ? StringComparison.OrdinalIgnoreCase
        : StringComparison.Ordinal;

    public static string Resolve(string path)
    {
        var current = Trim(Path.GetFullPath(path));
        var missing = new Stack<string>();
        while (true)
        {
            if (Exists(current) && Final(current) is { } resolved)
            {
                while (missing.Count > 0)
                    resolved = Path.Join(resolved, missing.Pop());
                return Trim(resolved);
            }

            if (Path.GetDirectoryName(current) is not { } parent)
                return Trim(Path.GetFullPath(path));
            missing.Push(Path.GetFileName(current));
            current = parent;
        }
    }

    /// <summary>True when either path equals the other or lies inside it.</summary>
    public static bool Overlaps(string first, string second) => IsSameOrWithin(first, second) || IsSameOrWithin(second, first);

    private static bool IsSameOrWithin(string path, string root)
    {
        if (string.Equals(path, root, Comparison))
            return true;
        var prefix = Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar;
        return path.StartsWith(prefix, Comparison);
    }

    private static string Trim(string path) => Path.TrimEndingDirectorySeparator(path);

    private static bool Exists(string path) => File.Exists(path) || Directory.Exists(path);

    private static string? Final(string path) => OperatingSystem.IsWindows() ? WindowsFinalPath(path) : UnixRealPath(path);

    private static string? UnixRealPath(string path)
    {
        var resolved = realpath(path, IntPtr.Zero);
        if (resolved == IntPtr.Zero)
            return null;
        try
        {
            return Marshal.PtrToStringUTF8(resolved);
        }
        finally
        {
            free(resolved);
        }
    }

    private static string? WindowsFinalPath(string path)
    {
        const uint shareAll = 7;
        const uint openExisting = 3;
        const uint backupSemantics = 0x02000000;
        using var handle = CreateFileW(path, 0, shareAll, IntPtr.Zero, openExisting, backupSemantics, IntPtr.Zero);
        if (handle.IsInvalid)
            return null;
        var buffer = new char[1024];
        var length = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Length, 0);
        if (length == 0 || length >= buffer.Length)
            return null;
        var final = new string(buffer, 0, (int)length);
        return final.StartsWith(@"\?\UNC\", StringComparison.Ordinal) ? @"\\" + final[8..]
            : final.StartsWith(@"\?\", StringComparison.Ordinal) ? final[4..]
            : final;
    }

    [DllImport("libc", SetLastError = true, CharSet = CharSet.Ansi, BestFitMapping = false, ThrowOnUnmappableChar = true)]
    private static extern IntPtr realpath(string path, IntPtr resolved);

    [DllImport("libc")]
    private static extern void free(IntPtr pointer);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(
        string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetFinalPathNameByHandleW(SafeFileHandle handle, [Out] char[] buffer, uint length, uint flags);
}
