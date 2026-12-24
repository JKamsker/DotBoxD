using DotBoxD.Capabilities;
using DotBoxD.Kernels.Runtime.PinnedFiles;

namespace DotBoxD.Hosting.Capabilities;

/// <summary>
/// Binds private storage roots to plugin IDs so one plugin's root can never equal, contain or lie
/// inside another plugin's root. Roots are canonicalized through a pinned directory handle, so
/// differently spelled paths (case, 8.3 short names, separators) for one directory are recognized,
/// and a root or any of its ancestors that is a link or reparse point is rejected.
/// </summary>
/// <remarks>
/// <see cref="Shared"/> is the process-wide default used by <see cref="CapabilityStorageBroker"/>
/// and the worker capability service, matching the process-wide storage quota locks. Hosts that run
/// independent broker sets in one process can create and pass their own registry.
/// </remarks>
public sealed class CapabilityStorageRootRegistry
{
    private readonly List<(string PluginId, string Root)> _roots = [];
    private readonly object _gate = new();

    /// <summary>Process-wide registry used when no explicit registry is supplied.</summary>
    public static CapabilityStorageRootRegistry Shared { get; } = new();

    /// <summary>
    /// Registers an existing directory as a private root of <paramref name="pluginId"/> and returns its
    /// canonical path. Registering the same or a nested root for the same plugin is idempotent.
    /// </summary>
    /// <exception cref="ArgumentException">The root is not an existing local directory without links.</exception>
    /// <exception cref="InvalidOperationException">The root overlaps another plugin's root.</exception>
    public string Register(string pluginId, string root)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        string canonical;
        try
        {
            canonical = Canonicalize(root);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CapabilityStorageException)
        {
            throw new ArgumentException("A private storage root must be an existing local directory without links.", nameof(root), ex);
        }

        return Claim(pluginId, canonical)
            ? canonical
            : throw new InvalidOperationException("The storage root overlaps another plugin's private root.");
    }

    /// <summary>Removes a root registration. Returns false when the plugin did not own the root.</summary>
    public bool Unregister(string pluginId, string root)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        var candidates = new List<string> { Trim(Path.GetFullPath(root)) };
        try
        {
            candidates.Add(Canonicalize(root));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CapabilityStorageException)
        {
            // A removed directory can still be unregistered by its full path.
        }

        lock (_gate)
        {
            return _roots.RemoveAll(entry => string.Equals(entry.PluginId, pluginId, StringComparison.Ordinal) &&
                candidates.Any(candidate => string.Equals(entry.Root, candidate, CapabilityResourcePaths.PathComparison))) > 0;
        }
    }

    /// <summary>Returns the canonical roots registered for <paramref name="pluginId"/>.</summary>
    public IReadOnlyList<string> GetRoots(string pluginId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        lock (_gate)
        {
            return _roots.Where(entry => string.Equals(entry.PluginId, pluginId, StringComparison.Ordinal))
                .Select(entry => entry.Root).ToArray();
        }
    }

    internal static string Canonicalize(string directory)
    {
        using var pinned = PinnedDirectory.Pin(Path.GetFullPath(directory));
        return Trim(pinned.CanonicalPath);
    }

    /// <summary>Registers a canonical root unless it overlaps a root owned by another plugin.</summary>
    internal bool Claim(string pluginId, string canonicalRoot)
    {
        lock (_gate)
        {
            if (_roots.Any(entry => !string.Equals(entry.PluginId, pluginId, StringComparison.Ordinal) &&
                    (IsWithinOrEqual(canonicalRoot, entry.Root) || IsWithinOrEqual(entry.Root, canonicalRoot))))
            {
                return false;
            }

            if (!_roots.Any(entry => string.Equals(entry.PluginId, pluginId, StringComparison.Ordinal) &&
                    string.Equals(entry.Root, canonicalRoot, CapabilityResourcePaths.PathComparison)))
            {
                _roots.Add((pluginId, canonicalRoot));
            }

            return true;
        }
    }

    /// <summary>
    /// Checks whether a canonical directory is inside or equal to another plugin's root, or, when
    /// <paramref name="includeContained"/> is set, contains one.
    /// </summary>
    internal bool IsForeign(string pluginId, string canonicalPath, bool includeContained)
    {
        lock (_gate)
        {
            return _roots.Any(entry => !string.Equals(entry.PluginId, pluginId, StringComparison.Ordinal) &&
                (IsWithinOrEqual(canonicalPath, entry.Root) ||
                 (includeContained && IsWithinOrEqual(entry.Root, canonicalPath))));
        }
    }

    internal static bool IsWithinOrEqual(string path, string root)
    {
        var normalizedPath = CapabilityResourcePaths.Normalize(path).TrimEnd('/');
        var normalizedRoot = CapabilityResourcePaths.Normalize(root).TrimEnd('/');
        return string.Equals(normalizedPath, normalizedRoot, CapabilityResourcePaths.PathComparison) ||
               normalizedPath.StartsWith(normalizedRoot + "/", CapabilityResourcePaths.PathComparison);
    }

    private static string Trim(string path) => Path.TrimEndingDirectorySeparator(path);
}
