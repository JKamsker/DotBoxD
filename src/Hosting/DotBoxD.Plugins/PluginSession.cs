using System.Diagnostics.CodeAnalysis;
using DotBoxD.Kernels.Model;
using DotBoxD.Plugins.Kernel;
using DotBoxD.Plugins.Runtime;

namespace DotBoxD.Plugins;

/// <summary>
/// Server-side owner of the kernels installed over one connection. Each kernel it installs is tagged
/// with this session as its owner, so another session cannot replace or mutate it. Disposing the
/// session — e.g. from a transport disconnect handler — revokes and unregisters every kernel it owns.
/// </summary>
/// <remarks>The install/stage/promote surface lives in the <c>PluginSession.Install.cs</c> partial.</remarks>
public sealed partial class PluginSession : IDisposable, IAsyncDisposable
{
    private readonly PluginServer _server;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly HashSet<string> _ownedInstallIds = new(StringComparer.Ordinal);

    // Copy of _ownedInstallIds published after every change, so ownership checks never wait behind an install that
    // holds _gate while it validates and prepares a package.
    private HashSet<string> _ownedSnapshot = new(StringComparer.Ordinal);
    private readonly PluginSessionInstallLimiter? _limiter;
    private int _disposed;

    internal PluginSession(
        PluginServer server,
        DotBoxD.Capabilities.CapabilitySession? capabilitySession,
        PluginSessionOptions? options)
    {
        _server = server;
        CapabilitySession = capabilitySession;
        _limiter = options is { HasLimits: true } ? new PluginSessionInstallLimiter(options) : null;
        KernelIdNamespace = options?.KernelIdNamespace;
    }

    /// <summary>
    /// The kernel id namespace the host gave this session (<see cref="PluginSessionOptions.KernelIdNamespace"/>), or
    /// <see langword="null"/> for the shared namespace. Every plugin id this session installs, reads, updates or
    /// uninstalls is resolved within it.
    /// </summary>
    public string? KernelIdNamespace { get; }

    /// <summary>
    /// Host-owned capability session bound by <see cref="PluginServer.CreateSession(DotBoxD.Capabilities.CapabilitySession)"/>,
    /// or <see langword="null"/> for an unbound session. Installs through a bound session must use a manifest
    /// whose plugin id equals this identity, and a shared capability policy must match it. Select install
    /// policies from this identity, never from the untrusted package.
    /// </summary>
    public DotBoxD.Capabilities.CapabilitySession? CapabilitySession { get; }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        _server.ThrowIfDisposed();
    }

    /// <summary>
    /// Updates live settings for a kernel this session owns. Rejects ids the session does not own so
    /// one plugin cannot tune another plugin's kernel.
    /// </summary>
    public async ValueTask UpdateSettingsAsync(
        string pluginId,
        IReadOnlyDictionary<string, object?> values,
        bool atomic = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pluginId);
        ArgumentNullException.ThrowIfNull(values);

        InstalledKernel kernel;
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ThrowIfDisposed();
            if (!_server.Kernels.TryGet(KernelIdNamespace, pluginId, out var ownedKernel) ||
                !ReferenceEquals(ownedKernel.OwnerId, this) ||
                !_ownedInstallIds.Contains(ownedKernel.InstallId))
            {
                throw new SandboxValidationException([
                    new SandboxDiagnostic(
                        "DBXK061",
                        $"plugin id '{pluginId}' is not owned by this session.")
                ]);
            }

            kernel = ownedKernel;
        }
        finally
        {
            _gate.Release();
        }

        await kernel.ModifySettingsAsync(values, atomic, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Whether this (non-disposed) session currently owns <paramref name="pluginId"/>.</summary>
    public bool Owns(string pluginId)
    {
        return TryGetOwned(pluginId, out _);
    }

    /// <summary>
    /// Atomically fetches the kernel currently registered under <paramref name="pluginId"/> AND verifies this
    /// session owns it, returning that exact instance. Use this instead of a separate <see cref="Owns"/> + registry
    /// lookup so authorization binds to the kernel actually returned — there is no window in which a same-id
    /// hot-replace could swap a different kernel in between the check and the fetch.
    /// </summary>
    public bool TryGetOwned(string pluginId, [MaybeNullWhen(false)] out InstalledKernel kernel)
    {
        ArgumentNullException.ThrowIfNull(pluginId);
        _server.ThrowIfDisposed();
        if (Volatile.Read(ref _disposed) == 0 &&
            _server.Kernels.TryGet(KernelIdNamespace, pluginId, out var owned) &&
            ReferenceEquals(owned.OwnerId, this) &&
            Volatile.Read(ref _ownedSnapshot).Contains(owned.InstallId))
        {
            kernel = owned;
            return true;
        }

        kernel = null;
        return false;
    }

    public bool Uninstall(string pluginId)
    {
        ArgumentNullException.ThrowIfNull(pluginId);
        string installId;
        _gate.Wait();
        try
        {
            ThrowIfDisposed();
            if (!_server.Kernels.TryGet(KernelIdNamespace, pluginId, out var kernel) ||
                !ReferenceEquals(kernel.OwnerId, this) ||
                !_ownedInstallIds.Remove(kernel.InstallId))
            {
                return false;
            }

            PublishOwned();
            installId = kernel.InstallId;
        }
        finally
        {
            _gate.Release();
        }

        return _server.UninstallOwned(this, installId);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        // Wait for any in-flight install to finish (it holds the gate) so the just-installed kernel is
        // captured here and not orphaned, then revoke + unregister everything this session owns.
        string[] owned;
        _gate.Wait();
        try
        {
            owned = [.. _ownedInstallIds];
            _ownedInstallIds.Clear();
            PublishOwned();
        }
        finally
        {
            _gate.Release();
        }

        foreach (var installId in owned)
        {
            _server.UninstallOwned(this, installId);
        }
    }

    // Refuses an install past this session's PluginSessionOptions limits before anything is validated or compiled.
    // Callers hold _gate.
    private void AdmitInstall(PluginPackage package, bool staged)
    {
        if (_limiter is null)
        {
            return;
        }

        // Prune first so kernels the host removed, or that were revoked, no longer hold a slot.
        PruneUnregisteredInstallIds();
        _limiter.Admit(_ownedInstallIds.Count, () => ReplacesOwnedKernel(package), staged);
    }

    // Whether installing the package retires a kernel this session owns: a non-local-terminal package whose plugin id
    // is currently held by this session. A malformed package is never a replacement; validation rejects it later.
    private bool ReplacesOwnedKernel(PluginPackage package)
    {
        var manifest = package.Manifest;
        return manifest?.PluginId is { } pluginId &&
               manifest.Subscriptions is { } subscriptions &&
               !subscriptions.Any(static subscription => subscription is null) &&
               !LocalTerminalIdentity.IsLocalTerminal(manifest) &&
               _server.Kernels.TryGetCurrent(KernelIdNamespace, pluginId, out var current) &&
               ReferenceEquals(current.OwnerId, this) &&
               _ownedInstallIds.Contains(current.InstallId);
    }

    // Callers hold _gate.
    private void TrackOwnedInstall(InstalledKernel kernel)
    {
        _ownedInstallIds.Add(kernel.InstallId);
        _server.Kernels.RemoveUnregistered(_ownedInstallIds);
        PublishOwned();
    }

    // Drops ids whose kernels are no longer registered (displaced by a same-id reinstall or promotion, or removed by
    // the host) so the owned set does not grow with every hot-replace. Costs one pass over this session's own ids,
    // not a copy of the server registry. Callers hold _gate.
    private void PruneUnregisteredInstallIds()
    {
        if (_server.Kernels.RemoveUnregistered(_ownedInstallIds) > 0)
        {
            PublishOwned();
        }
    }

    // Callers hold _gate.
    private void PublishOwned() => Volatile.Write(ref _ownedSnapshot, new HashSet<string>(_ownedInstallIds, StringComparer.Ordinal));

    public ValueTask DisposeAsync()
    {
        Dispose();
        return ValueTask.CompletedTask;
    }
}
