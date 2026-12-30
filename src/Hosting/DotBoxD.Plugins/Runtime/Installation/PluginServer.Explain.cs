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
    /// Runs the package and policy checks of an install of <paramref name="package"/> without installing it, and
    /// explains them: the diagnostics those checks throw, each capability with the reason it is denied, the host bindings
    /// it reaches and its lowered operations. Uses this server's bindings and, when <paramref name="policy"/> is
    /// <see langword="null"/>, its default policy. A package with an RPC entrypoint is
    /// explained as <see cref="InstallServerExtensionAsync"/>, any other as <see cref="InstallAsync"/>.
    /// <para>
    /// Not covered, because only a real install can decide them: session install limits, and whether another
    /// session already owns the plugin id. Compilation is not covered either; a failure there shows on the first
    /// run that needs the compiled entrypoint. Wiring checks more, for example that the event is registered, that a
    /// result hook returns the type of the event's <c>[Hook]</c>, and that the package declares the <c>[Capability]</c>
    /// of each event property it receives (<c>DBXK044</c>).
    /// </para>
    /// <para>
    /// Each call costs about as much as preparing the package, and the result names host policy details. Offer it
    /// to the host's operator, not to plugins.
    /// </para>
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
        cancellationToken.ThrowIfCancellationRequested();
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
            InstallPermissions = installPolicy.CapabilityPolicy is { } shared
                ? SharedInstallPermissions(shared, session, package)
                : [],
            Plan = plan
        };
    }

    // The install itself needs shared permissions that no module lists; without them the only diagnostic is
    // "shared policy denies installation or execution".
    private static IReadOnlyList<CapabilityExplanation> SharedInstallPermissions(
        CapabilityPolicy shared,
        CapabilitySession? session,
        PluginPackage package)
    {
        var now = DateTimeOffset.UtcNow;
        var mismatch = PluginInstallIdentityValidator.MatchesPackage(shared.Identity, package)
            ? null
            : $"The package is '{package.Manifest.PluginId}' version '{package.Module.Version}', but the policy " +
              $"is for '{shared.Identity.Id}' version '{shared.Identity.Version}'.";
        return InstalledKernelPermissions.InstallPermissions(package.Manifest)
            .Where(permission => permission.Resource is not null)
            .Distinct()
            .Select(permission => CapabilityAuthorizer.Explain(
                shared, session, permission.Id, permission.Resource, permission.Action, now))
            .Select(explanation => mismatch is not null && explanation.Reason is not (CapabilityDenialReason.SessionMissing
                or CapabilityDenialReason.PolicyNotCurrent or CapabilityDenialReason.IdentityMismatch)
                ? explanation with
                {
                    Allowed = false,
                    Reason = CapabilityDenialReason.IdentityMismatch,
                    Detail = mismatch
                }
                : explanation)
            .ToArray()
            .AsReadOnly();
    }
}
