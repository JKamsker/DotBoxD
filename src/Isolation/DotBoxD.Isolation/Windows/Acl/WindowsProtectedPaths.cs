using System.Runtime.Versioning;

namespace DotBoxD.Isolation;

/// <summary>
/// Canonical locations whose DACLs the backend never edits. Checks run on the path resolved from
/// the opened handle, so 8.3 names, substituted drives and links cannot alias around them.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class WindowsProtectedPaths
{
    private readonly string[] _trees;
    private readonly string[] _exact;
    private readonly string[] _childrenOf;

    private WindowsProtectedPaths(string[] trees, string[] exact, string[] childrenOf)
    {
        _trees = trees;
        _exact = exact;
        _childrenOf = childrenOf;
    }

    public static WindowsProtectedPaths Create(string stateDirectory)
    {
        var trees = Canonical(
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetEnvironmentVariable("ProgramW6432"),
            stateDirectory);
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var users = string.IsNullOrEmpty(profile) ? null : Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(profile));
        var exact = Canonical(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            Environment.GetEnvironmentVariable("PUBLIC"),
            profile,
            users,
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            string.IsNullOrEmpty(profile) ? null : Path.Combine(profile, "AppData"),
            string.IsNullOrEmpty(profile) ? null : Path.Combine(profile, "AppData", "LocalLow"));
        // Every user profile root is protected, not only the current user's.
        var childrenOf = Canonical(users);
        return new WindowsProtectedPaths(trees, exact, childrenOf);
    }

    /// <summary>True for drive roots, protected trees and protected directories themselves.</summary>
    public bool IsProtected(string canonicalPath)
    {
        if (Path.GetPathRoot(canonicalPath) is { } root &&
            WindowsPathHandle.PathsEqual(root, canonicalPath))
        {
            return true;
        }

        return _trees.Any(tree => WindowsPathHandle.IsWithin(tree, canonicalPath)) ||
            _exact.Any(path => WindowsPathHandle.PathsEqual(path, canonicalPath)) ||
            _childrenOf.Any(parent => Path.GetDirectoryName(canonicalPath) is { } directory &&
                WindowsPathHandle.PathsEqual(parent, directory));
    }

    private static string[] Canonical(params string?[] paths)
    {
        var result = new List<string>();
        foreach (var path in paths)
        {
            if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
            {
                continue;
            }

            var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
            result.Add(full);
            try
            {
                using var handle = WindowsPathHandle.TryOpen(full, writeDac: false, out _);
                if (handle is not null && !WindowsPathHandle.PathsEqual(handle.CanonicalPath, full))
                {
                    result.Add(handle.CanonicalPath);
                }
            }
            catch (Exception exception) when (exception is WorkerLaunchException or System.ComponentModel.Win32Exception)
            {
                // Keep the lexical form; locations that cannot be resolved still match by name.
            }
        }

        return [.. result];
    }
}
