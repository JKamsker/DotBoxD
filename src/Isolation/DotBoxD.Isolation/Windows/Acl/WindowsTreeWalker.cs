using System.IO.Enumeration;
using System.Runtime.Versioning;

namespace DotBoxD.Isolation;

/// <summary>Bounded depth-first walk that never descends into reparse points.</summary>
[SupportedOSPlatform("windows")]
internal static class WindowsTreeWalker
{
    private static readonly EnumerationOptions Options = new()
    {
        RecurseSubdirectories = false,
        AttributesToSkip = 0,
        IgnoreInaccessible = false,
        ReturnSpecialDirectories = false
    };

    /// <summary>Visits every descendant of <paramref name="root"/> (not the root itself).</summary>
    /// <returns>False when the walk stopped at <paramref name="maxEntries"/>.</returns>
    public static bool Walk(string root, int maxEntries, Action<string, FileAttributes> visit)
    {
        var pending = new Stack<string>();
        pending.Push(root);
        var visited = 0;
        while (pending.Count > 0)
        {
            var directory = pending.Pop();
            var entries = new FileSystemEnumerable<(string Path, FileAttributes Attributes)>(
                directory,
                static (ref FileSystemEntry entry) => (entry.ToFullPath(), entry.Attributes),
                Options);
            foreach (var (path, attributes) in entries)
            {
                if (++visited > maxEntries)
                {
                    return false;
                }

                visit(path, attributes);
                if ((attributes & FileAttributes.Directory) != 0 && (attributes & FileAttributes.ReparsePoint) == 0)
                {
                    pending.Push(path);
                }
            }
        }

        return true;
    }
}
