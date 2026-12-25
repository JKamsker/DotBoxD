using DotBoxD.Capabilities;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Validation;
using DotBoxD.Plugins.Inspection;
using DotBoxD.Plugins.Kernel;
using DotBoxD.Plugins.Runtime;

namespace DotBoxD.Plugins;

public sealed partial class PluginServer
{
    /// <summary>
    /// Explains how this server would decide an install of <paramref name="package"/>, without installing it:
    /// the diagnostics an install would throw, each capability with the reason it is denied, the host bindings
    /// it reaches and its lowered operations. Uses this server's bindings and, when <paramref name="policy"/> is
    /// <see langword="null"/>, its default policy. A package with an RPC entrypoint is
    /// explained as <see cref="InstallServerExtensionAsync"/>, any other as <see cref="InstallAsync"/>. An accepted
    /// package is not compiled, so a compiler failure is
    /// not reported. The result names host policy details; do not send it to the plugin.
    /// </summary>
    public ValueTask<KernelInspection> ExplainInstallAsync(
        PluginPackage package,
        SandboxPolicy? policy = null,
        CancellationToken cancellationToken = default)
        => ExplainInstallCoreAsync(package, policy, session: null, cancellationToken);

    internal async ValueTask<KernelInspection> ExplainInstallCoreAsync(
        PluginPackage package,
        SandboxPolicy? policy,
        CapabilitySession? session,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(package);
        ThrowIfDisposed();
        PluginPackageRootValidator.Validate(package);
        var installPolicy = policy ?? _defaultPolicy;
        ExecutionPlan? plan = null;
        IReadOnlyList<SandboxDiagnostic> diagnostics = [];
        try
        {
            plan = await PrepareInstallAsync(
                    package,
                    installPolicy,
                    session,
                    asServerExtension: package.Manifest.RpcEntrypoint is not null,
                    cancellationToken)
                .ConfigureAwait(false);
        }
        catch (SandboxValidationException exception)
        {
            diagnostics = exception.Diagnostics;
        }

        // The install pipeline decides; this pass only collects the facts that explain the decision.
        var facts = new ModuleValidator().Validate(package.Module, _host.Bindings, installPolicy);
        var inspection = PluginInspection.Build(
            package.Module, _host.Bindings, installPolicy, session, facts, package.Manifest.RequiredCapabilities);
        return inspection with
        {
            Accepted = plan is not null,
            Diagnostics = diagnostics,
            Capabilities = installPolicy.CapabilityPolicy is { } shared
                ? [.. inspection.Capabilities, .. SharedInstallPermissions(shared, session, package.Manifest)]
                : inspection.Capabilities,
            Plan = plan
        };
    }

    // The install itself needs shared permissions that no module lists; without them the only diagnostic is
    // "shared policy denies installation or execution".
    private static IEnumerable<InspectedCapability> SharedInstallPermissions(
        CapabilityPolicy shared,
        CapabilitySession? session,
        PluginManifest manifest)
    {
        var now = DateTimeOffset.UtcNow;
        return InstalledKernelPermissions.InstallPermissions(manifest)
            .Distinct()
            .Select(permission => new InspectedCapability(
                CapabilityAuthorizer.Explain(shared, session, permission.Id, permission.Resource, permission.Action, now),
                Requested: shared.Requested.Any(request => string.Equals(request.Id, permission.Id, StringComparison.Ordinal)),
                Required: true,
                Bindings: []));
    }
}
