using DotBoxD.Plugins.Kernel;
using DotBoxD.Plugins.Runtime;
using DotBoxD.Plugins.Runtime.Rpc;

namespace DotBoxD.Plugins;

public sealed partial class PluginServer
{
    private async ValueTask<InstalledKernelPool> InstallPoolCoreAsync(
        PluginPackage package,
        int degreeOfParallelism,
        SandboxPolicy? policy,
        CancellationToken cancellationToken)
    {
        if (degreeOfParallelism <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(degreeOfParallelism),
                degreeOfParallelism,
                "kernel pool degree of parallelism must be positive.");
        }

        ArgumentNullException.ThrowIfNull(package);
        ThrowIfDisposed();
        var plan = await PrepareInstallAsync(
                package,
                policy ?? _defaultPolicy,
                session: null,
                asServerExtension: false,
                cancellationToken)
            .ConfigureAwait(false);
        ThrowIfDisposed();
        var kernels = new InstalledKernel[degreeOfParallelism];
        for (var i = 0; i < kernels.Length; i++)
        {
            kernels[i] = new InstalledKernel(_host, plan, package, _executionMode);
        }

        var pool = new InstalledKernelPool(kernels);
        try
        {
            // Every pool member shares one plan, so one precompile pins the executables for all of them.
            await kernels[0].PrecompileAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            pool.Revoke();
            throw;
        }

        lock (_poolGate)
        {
            _kernelPools.Add(pool);
        }

        if (IsDisposedAfterRegistration())
        {
            // Dispose may have snapshotted the pools before this one was added; revoking is idempotent.
            lock (_poolGate)
            {
                _kernelPools.Remove(pool);
            }

            pool.Revoke();
            throw new ObjectDisposedException(nameof(PluginServer));
        }

        return pool;
    }

    private async ValueTask<InstalledKernel> InstallServerExtensionCoreAsync(
        PluginPackage package,
        SandboxPolicy? policy,
        object? owner,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(package);
        ThrowIfDisposed();
        var session = (owner as PluginSession)?.CapabilitySession;
        var plan = await PrepareInstallAsync(
                package,
                policy ?? _defaultPolicy,
                session,
                asServerExtension: true,
                cancellationToken)
            .ConfigureAwait(false);
        var kernel = new InstalledKernel(_host, plan, package, _executionMode, owner, session);
        await PrecompileOrRevokeAsync(kernel, cancellationToken).ConfigureAwait(false);
        var replaced = AddKernel(kernel);
        if (replaced is not null)
        {
            RemoveKernelReferences(replaced);
        }

        ClearServerExtensionRegistrations(kernel);
        ThrowIfDisposedAfterRegistration(kernel);
        return kernel;
    }

    private async ValueTask<InstalledKernel> InstallCoreAsync(
        PluginPackage package,
        SandboxPolicy? policy,
        object? owner,
        CancellationToken cancellationToken,
        bool deferActivation = false)
    {
        ArgumentNullException.ThrowIfNull(package);
        ThrowIfDisposed();
        var session = (owner as PluginSession)?.CapabilitySession;
        var plan = await PrepareInstallAsync(
                package,
                policy ?? _defaultPolicy,
                session,
                asServerExtension: false,
                cancellationToken)
            .ConfigureAwait(false);
        var kernel = new InstalledKernel(_host, plan, package, _executionMode, owner, session);
        await PrecompileOrRevokeAsync(kernel, cancellationToken).ConfigureAwait(false);
        if (deferActivation)
        {
            // Register as a non-current instance only; the caller wires it and then promotes it (which revokes the
            // incumbent). A wiring failure rolls this instance back with the incumbent untouched.
            Kernels.AddInstance(kernel);
            RegisterKernelRevocationCleanup(kernel);
            ThrowIfDisposedAfterRegistration(kernel);
            return kernel;
        }

        var replaced = AddKernel(kernel);
        if (replaced is not null)
        {
            DetachReplacedKernel(replaced);
        }

        ThrowIfDisposedAfterRegistration(kernel);
        return kernel;
    }

    // Every check of the package and policy. ExplainInstallAsync runs the same method, so the two cannot disagree
    // about them. Registration can still reject the kernel, for example when another session owns its id.
    private async ValueTask<ExecutionPlan> PrepareInstallAsync(
        PluginPackage package,
        SandboxPolicy installPolicy,
        Capabilities.CapabilitySession? session,
        bool asServerExtension,
        CancellationToken cancellationToken)
    {
        if (asServerExtension)
        {
            RpcKernelPackageValidator.Validate(package);
        }
        else
        {
            PluginPackageValidator.Validate(package);
        }

        var (sandboxModule, sandboxPolicy) = PrepareSandboxInputs(package, installPolicy, session, cancellationToken);
        var plan = await _host.PrepareAsync(sandboxModule, sandboxPolicy, cancellationToken).ConfigureAwait(false);
        if (asServerExtension)
        {
            RpcKernelPackageValidator.ValidatePrepared(package, plan, installPolicy);
        }
        else
        {
            PluginPackageValidator.ValidatePrepared(package, plan, Events, installPolicy);
        }

        // The kernel builds its store the same way; checking here lets an explanation see a default the policy refuses.
        _ = LiveSettingStore.FromDefinitions(package.Manifest.LiveSettings, plan.Budget.MaxStringLength);
        return plan;
    }

    // A kernel that never reaches the registry must still release the compiled executables it pinned.
    private static async ValueTask PrecompileOrRevokeAsync(InstalledKernel kernel, CancellationToken cancellationToken)
    {
        try
        {
            await kernel.PrecompileAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            kernel.Revoke();
            throw;
        }
    }

    private InstalledKernel? AddKernel(InstalledKernel kernel)
    {
        if (!LocalTerminalIdentity.IsLocalTerminal(kernel.Manifest))
        {
            var replaced = Kernels.Add(kernel);
            RegisterKernelRevocationCleanup(kernel);
            return replaced;
        }

        Kernels.AddInstance(kernel);
        RegisterKernelRevocationCleanup(kernel);
        return null;
    }

    private void RegisterKernelRevocationCleanup(InstalledKernel kernel)
        => kernel.RegisterRevocationCallback(RemoveRevokedKernel);

    private void RemoveRevokedKernel(InstalledKernel kernel)
    {
        var removed = Kernels.Remove(kernel);
        if (removed is null)
        {
            return;
        }

        RemoveKernelReferences(removed);
        ClearServerExtensionRegistrations(removed);
    }

    /// <summary>
    /// Installs an event kernel as a non-current <b>instance</b> so the caller can wire it before it displaces any
    /// same-id incumbent. Pair with <see cref="PromoteOwned"/> on wiring success or <see cref="UninstallOwned"/>
    /// on failure; until promoted, the incumbent (if any) stays current and un-revoked.
    /// </summary>
    internal ValueTask<InstalledKernel> InstallOwnedStagedAsync(
        PluginSession owner,
        PluginPackage package,
        SandboxPolicy? policy,
        CancellationToken cancellationToken)
        => InstallCoreAsync(package, policy, owner, cancellationToken, deferActivation: true);

    /// <summary>
    /// Promotes a staged install (see <see cref="InstallOwnedStagedAsync"/>) to current, revoking and detaching any
    /// prior same-id incumbent only now that wiring has succeeded. A local-terminal kernel is already a registered
    /// instance with no current-kernel semantics, so promotion is a no-op for it. No-op if the server is disposed.
    /// </summary>
    internal void PromoteOwned(PluginSession owner, InstalledKernel kernel)
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        if (LocalTerminalIdentity.IsLocalTerminal(kernel.Manifest))
        {
            return;
        }

        var replaced = Kernels.Promote(kernel);
        if (replaced is not null)
        {
            DetachReplacedKernel(replaced);
        }
    }

    // A replaced kernel may have been a server extension (same plugin id), so drop its contract registration too,
    // as Uninstall does; otherwise ServerExtension<T>() keeps resolving the revoked or wrong-kind kernel.
    private void DetachReplacedKernel(InstalledKernel replaced)
    {
        RemoveKernelReferences(replaced);
        ClearServerExtensionRegistrations(replaced);
    }

    // Dispose flips _disposed under _lifecycleGate before snapshotting the registry, so a kernel registered before
    // this check is revoked by that snapshot, and one registered after it is revoked here (its revocation callback
    // unregisters it and detaches its references).
    private void ThrowIfDisposedAfterRegistration(InstalledKernel kernel)
    {
        if (IsDisposedAfterRegistration())
        {
            kernel.Revoke();
            throw new ObjectDisposedException(nameof(PluginServer));
        }
    }

    private bool IsDisposedAfterRegistration()
    {
        lock (_lifecycleGate)
        {
            return Volatile.Read(ref _disposed) != 0;
        }
    }

}
