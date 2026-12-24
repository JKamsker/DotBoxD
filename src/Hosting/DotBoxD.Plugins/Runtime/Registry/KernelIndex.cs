using System.Diagnostics.CodeAnalysis;
using DotBoxD.Plugins.Kernel;

namespace DotBoxD.Plugins.Runtime;

/// <summary>
/// The lookup tables behind <see cref="KernelRegistry"/>. A kernel's plugin id is unique only within its kernel id
/// namespace (<see cref="InstalledKernel.KernelIdNamespace"/>), so the current kernel is keyed by namespace and id,
/// while the by-id list spans every namespace for host lookups that name no namespace. Not thread-safe: the registry
/// holds its lock around every call.
/// </summary>
internal sealed class KernelIndex
{
    private readonly Dictionary<(string? Namespace, string PluginId), InstalledKernel> _current = [];
    private readonly Dictionary<string, InstalledKernel> _byInstallId = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<InstalledKernel>> _byPluginId = new(StringComparer.Ordinal);

    public InstalledKernel[] Snapshot() => [.. _byInstallId.Values];

    public bool IsRegistered(InstalledKernel kernel)
        => _byInstallId.TryGetValue(kernel.InstallId, out var registered) && ReferenceEquals(registered, kernel);

    public bool ContainsInstallId(string installId) => _byInstallId.ContainsKey(installId);

    public bool TryGetByInstallId(string installId, [MaybeNullWhen(false)] out InstalledKernel kernel)
        => _byInstallId.TryGetValue(installId, out kernel);

    public bool TryGetCurrent(string? kernelIdNamespace, string pluginId, [MaybeNullWhen(false)] out InstalledKernel kernel)
        => _current.TryGetValue((kernelIdNamespace, pluginId), out kernel);

    /// <summary>
    /// Host lookup naming no namespace: the shared namespace's current kernel, then an install id, then the only
    /// kernel registered under the plugin id in any namespace. An id held in several namespaces resolves to nothing.
    /// </summary>
    public bool TryFind(string id, [MaybeNullWhen(false)] out InstalledKernel kernel)
    {
        if (_current.TryGetValue((null, id), out kernel) || _byInstallId.TryGetValue(id, out kernel))
        {
            return true;
        }

        if (_byPluginId.TryGetValue(id, out var principals) && principals.Count == 1)
        {
            kernel = principals[0];
            return true;
        }

        kernel = null;
        return false;
    }

    /// <summary>The same lookup confined to one namespace (<see langword="null"/> is the shared namespace).</summary>
    public bool TryFind(string? kernelIdNamespace, string id, [MaybeNullWhen(false)] out InstalledKernel kernel)
    {
        if (_current.TryGetValue((kernelIdNamespace, id), out kernel) ||
            (_byInstallId.TryGetValue(id, out kernel) && InNamespace(kernel, kernelIdNamespace)))
        {
            return true;
        }

        kernel = null;
        if (_byPluginId.TryGetValue(id, out var principals))
        {
            foreach (var candidate in principals)
            {
                if (!InNamespace(candidate, kernelIdNamespace))
                {
                    continue;
                }

                if (kernel is not null)
                {
                    kernel = null;
                    return false;
                }

                kernel = candidate;
            }
        }

        return kernel is not null;
    }

    /// <summary>A kernel in <paramref name="kernel"/>'s namespace, under its plugin id, that another owner holds.</summary>
    public bool HasForeignHolder(InstalledKernel kernel)
    {
        if (!_byPluginId.TryGetValue(kernel.Manifest.PluginId, out var existingKernels))
        {
            return false;
        }

        foreach (var existing in existingKernels)
        {
            if (ReferenceEquals(existing, kernel) ||
                !InNamespace(existing, kernel.KernelIdNamespace) ||
                ReferenceEquals(existing.OwnerId, kernel.OwnerId))
            {
                continue;
            }

            return true;
        }

        return false;
    }

    public void Add(InstalledKernel kernel, bool makeCurrent)
    {
        if (_byInstallId.ContainsKey(kernel.InstallId))
        {
            throw new InvalidOperationException($"kernel install id '{kernel.InstallId}' is already registered.");
        }

        _byInstallId[kernel.InstallId] = kernel;
        if (!_byPluginId.TryGetValue(kernel.Manifest.PluginId, out var principals))
        {
            principals = [];
            _byPluginId[kernel.Manifest.PluginId] = principals;
        }

        principals.Add(kernel);
        if (makeCurrent)
        {
            _current[Key(kernel)] = kernel;
        }
    }

    /// <summary>Makes <paramref name="kernel"/> current for its namespace and id, returning the kernel it displaces.</summary>
    public InstalledKernel? Displace(InstalledKernel kernel)
    {
        InstalledKernel? displaced = null;
        if (_current.TryGetValue(Key(kernel), out var existing) && !ReferenceEquals(existing, kernel))
        {
            displaced = existing;
            Remove(existing);
        }

        return displaced;
    }

    public void MakeCurrent(InstalledKernel kernel) => _current[Key(kernel)] = kernel;

    public void Remove(InstalledKernel kernel)
    {
        _byInstallId.Remove(kernel.InstallId);
        var key = Key(kernel);
        if (_current.TryGetValue(key, out var current) && ReferenceEquals(current, kernel))
        {
            _current.Remove(key);
        }

        if (_byPluginId.TryGetValue(kernel.Manifest.PluginId, out var principals))
        {
            principals.Remove(kernel);
            if (principals.Count == 0)
            {
                _byPluginId.Remove(kernel.Manifest.PluginId);
            }
        }
    }

    private static (string? Namespace, string PluginId) Key(InstalledKernel kernel)
        => (kernel.KernelIdNamespace, kernel.Manifest.PluginId);

    private static bool InNamespace(InstalledKernel kernel, string? kernelIdNamespace)
        => string.Equals(kernel.KernelIdNamespace, kernelIdNamespace, StringComparison.Ordinal);
}
