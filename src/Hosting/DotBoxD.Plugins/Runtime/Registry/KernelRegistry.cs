using System.Collections;
using System.Diagnostics.CodeAnalysis;
using DotBoxD.Kernels.Model;
using DotBoxD.Plugins.Kernel;
using DotBoxD.Plugins.Runtime;

namespace DotBoxD.Plugins;

/// <summary>
/// The kernels a <see cref="PluginServer"/> has installed. A plugin id names one current kernel per kernel id
/// namespace (<see cref="PluginSessionOptions.KernelIdNamespace"/>): sessions the host gives different namespaces can
/// install the same ids without meeting, while within one namespace an id another session holds is refused
/// (<c>DBXK060</c>). Kernels installed directly on the server, and by sessions without a namespace, share the
/// <see langword="null"/> namespace.
/// </summary>
public sealed class KernelRegistry : IEnumerable<InstalledKernel>
{
    private readonly object _gate = new();
    private readonly KernelIndex _index = new();

    /// <summary>
    /// The kernel registered under <paramref name="pluginId"/> or an install id. A plugin id resolves to the shared
    /// namespace's current kernel, or else to the only kernel holding it in any namespace; use
    /// <see cref="Get(string?, string)"/> for an id several namespaces hold.
    /// </summary>
    public InstalledKernel Get(string pluginId)
        => TryGet(pluginId, out var kernel)
            ? kernel
            : throw new KeyNotFoundException($"No kernel is registered for plugin or install id '{pluginId}'.");

    /// <summary>The kernel registered under <paramref name="pluginId"/> or an install id in one kernel id namespace.</summary>
    public InstalledKernel Get(string? kernelIdNamespace, string pluginId)
        => TryGet(kernelIdNamespace, pluginId, out var kernel)
            ? kernel
            : throw new KeyNotFoundException(
                $"No kernel is registered for plugin or install id '{pluginId}' in namespace '{kernelIdNamespace}'.");

    public TypedInstalledKernel<TState> Get<TState>(string pluginId) where TState : class
        => Get(pluginId).As<TState>();

    /// <summary>
    /// Probes installation state without throwing, letting an admin/host UI discover whether a
    /// plugin id is currently installed and read its live kernel without catching
    /// <see cref="KeyNotFoundException"/>. Resolves ids as <see cref="Get(string)"/> does.
    /// </summary>
    public bool TryGet(string pluginId, [MaybeNullWhen(false)] out InstalledKernel kernel)
    {
        ArgumentNullException.ThrowIfNull(pluginId);
        lock (_gate)
        {
            return _index.TryFind(pluginId, out kernel);
        }
    }

    /// <summary>
    /// Finds the kernel registered under <paramref name="pluginId"/> (or an install id) in one kernel id namespace;
    /// <see langword="null"/> is the shared namespace. Kernels in other namespaces are never returned.
    /// </summary>
    public bool TryGet(string? kernelIdNamespace, string pluginId, [MaybeNullWhen(false)] out InstalledKernel kernel)
    {
        ArgumentNullException.ThrowIfNull(pluginId);
        lock (_gate)
        {
            return _index.TryFind(kernelIdNamespace, pluginId, out kernel);
        }
    }

    /// <summary>
    /// Returns a stable snapshot of the currently installed kernels for inventory rendering. The
    /// returned list is detached from registry internals, so it is safe to enumerate while installs
    /// and uninstalls continue concurrently.
    /// </summary>
    public IReadOnlyList<InstalledKernel> Snapshot()
    {
        lock (_gate)
        {
            return _index.Snapshot();
        }
    }

    /// <summary>
    /// Enumerates the currently installed kernels over a stable snapshot, so an admin/host UI can
    /// iterate the inventory directly (for example with <c>foreach</c> or LINQ) without taking a
    /// dependency on <see cref="Snapshot"/>. Enumeration is detached from registry internals and is
    /// therefore unaffected by concurrent installs and uninstalls.
    /// </summary>
    public IEnumerator<InstalledKernel> GetEnumerator() => Snapshot().GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    internal bool TryGetCurrent(string? kernelIdNamespace, string pluginId, [MaybeNullWhen(false)] out InstalledKernel kernel)
    {
        lock (_gate)
        {
            return _index.TryGetCurrent(kernelIdNamespace, pluginId, out kernel);
        }
    }

    // Drops ids that are no longer registered, costing one pass over the caller's (exclusively owned) set.
    internal int RemoveUnregistered(HashSet<string> installIds)
    {
        lock (_gate)
        {
            return installIds.RemoveWhere(installId => !_index.ContainsInstallId(installId));
        }
    }

    internal InstalledKernel GetByKernelType<TKernel>() where TKernel : class
    {
        var pluginId = KernelTypeMetadata.PluginId(typeof(TKernel), KernelPackageRegistry.Resolve);
        return Get(pluginId);
    }

    internal InstalledKernel? Add(InstalledKernel kernel)
    {
        InstalledKernel? revoke;
        lock (_gate)
        {
            EnsureOwnerCanUsePrincipal(kernel);
            revoke = _index.Displace(kernel);
            _index.Add(kernel, makeCurrent: true);
        }

        revoke?.Revoke();
        return revoke;
    }

    internal void AddInstance(InstalledKernel kernel)
    {
        lock (_gate)
        {
            EnsureOwnerCanUsePrincipal(kernel);
            _index.Add(kernel, makeCurrent: false);
        }
    }

    /// <summary>
    /// Promotes an already-registered instance (added via <see cref="AddInstance"/>) to be the current kernel for
    /// its plugin id, revoking and removing any prior same-id incumbent and returning it. This lets a caller fully
    /// wire a freshly installed kernel <b>before</b> it displaces the incumbent, so a wiring failure can roll the
    /// new instance back with the incumbent still live and un-revoked (revocation is a one-way latch, so revoking
    /// before wiring succeeds could never be undone).
    /// </summary>
    internal InstalledKernel? Promote(InstalledKernel kernel)
    {
        InstalledKernel? revoke;
        lock (_gate)
        {
            if (!_index.IsRegistered(kernel))
            {
                throw new InvalidOperationException(
                    $"kernel install id '{kernel.InstallId}' is not registered as an instance and cannot be promoted.");
            }

            revoke = _index.Displace(kernel);
            _index.MakeCurrent(kernel);
        }

        revoke?.Revoke();
        return revoke;
    }

    /// <summary>
    /// Removes and revokes a kernel instance only if it is owned by <paramref name="owner"/> (or has no owner),
    /// so a session disposal never tears down another session's same-principal kernel.
    /// </summary>
    internal InstalledKernel? RemoveOwned(PluginSession owner, string installId)
    {
        InstalledKernel? kernel;
        lock (_gate)
        {
            if (!_index.TryGetByInstallId(installId, out kernel) ||
                (kernel.OwnerId is not null && !ReferenceEquals(kernel.OwnerId, owner)))
            {
                return null;
            }

            _index.Remove(kernel);
        }

        kernel.Revoke();
        return kernel;
    }

    internal InstalledKernel? Remove(string pluginId)
    {
        InstalledKernel? kernel;
        lock (_gate)
        {
            if (!_index.TryFind(pluginId, out kernel))
            {
                return null;
            }

            _index.Remove(kernel);
        }

        kernel.Revoke();
        return kernel;
    }

    internal InstalledKernel? Remove(InstalledKernel kernel)
    {
        lock (_gate)
        {
            if (!_index.IsRegistered(kernel))
            {
                return null;
            }

            _index.Remove(kernel);
        }

        kernel.Revoke();
        return kernel;
    }

    private void EnsureOwnerCanUsePrincipal(InstalledKernel kernel)
    {
        if (_index.HasForeignHolder(kernel))
        {
            throw new SandboxValidationException([
                new SandboxDiagnostic(
                    "DBXK060",
                    $"plugin id '{kernel.Manifest.PluginId}' is owned by another session and cannot be replaced.")
            ]);
        }
    }
}
