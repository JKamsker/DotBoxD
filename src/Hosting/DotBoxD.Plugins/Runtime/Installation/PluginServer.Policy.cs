using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Policies;
using DotBoxD.Plugins.Runtime.Validation;

namespace DotBoxD.Plugins;

using DotBoxD.Kernels;

public sealed partial class PluginServer
{
    private (SandboxModule Module, SandboxPolicy Policy) PrepareSandboxInputs(
        PluginPackage package,
        SandboxPolicy installPolicy)
    {
        ValidateSharedCapabilityPolicy(package, installPolicy);
        var includeNonBindingCapabilities = package.Manifest.RpcEntrypoint is null;
        ValidatePluginCapabilityRequests(package.Module, installPolicy, includeNonBindingCapabilities);
        var nonBindingCapabilities = includeNonBindingCapabilities
            ? PluginManifestCapabilityValidator
                .NonBindingRequiredCapabilities(package.Manifest, package.Module)
                .Concat(NonBindingCapabilityRequests(package.Module))
                .ToHashSet(StringComparer.Ordinal)
            : new HashSet<string>(StringComparer.Ordinal);
        ValidateNonBindingCapabilities(package.Manifest, installPolicy, nonBindingCapabilities);
        var discoveryModule = package.Module with
        {
            CapabilityRequests = includeNonBindingCapabilities
                ? package.Module.CapabilityRequests
                    .Where(static request => !PluginManifestCapabilityValidator.IsKnownNonBindingCapability(request.Id))
                    .ToArray()
                : package.Module.CapabilityRequests
        };
        var requiredCapabilities = _host.GetRequiredCapabilities(discoveryModule, installPolicy)
            .ToHashSet(StringComparer.Ordinal);
        requiredCapabilities.UnionWith(nonBindingCapabilities);
        var requestedCapabilities = package.Module.CapabilityRequests
            .Select(static request => request.Id)
            .ToHashSet(StringComparer.Ordinal);
        var grants = installPolicy.Grants
            .Where(grant =>
                MatchesRequiredCapability(grant.Id, requiredCapabilities) ||
                MatchesRequiredCapability(grant.Id, requestedCapabilities))
            .ToArray();
        var runtimeRequests = package.Module.CapabilityRequests
            .Where(request =>
                !includeNonBindingCapabilities ||
                !PluginManifestCapabilityValidator.IsKnownNonBindingCapability(request.Id))
            .Concat(nonBindingCapabilities
                .Order(StringComparer.Ordinal)
                .Select(static capability => new CapabilityRequest(capability, "non-binding runtime capability")))
            .ToArray();
        return (package.Module with { CapabilityRequests = runtimeRequests }, installPolicy with { Grants = grants });
    }

    private static void ValidateSharedCapabilityPolicy(PluginPackage package, SandboxPolicy policy)
    {
        if (policy.CapabilityPolicy is not { } shared)
        {
            return;
        }

        var diagnostics = new List<SandboxDiagnostic>();
        var session = new Capabilities.CapabilitySession(shared.Identity, shared.Version, shared.RevocationToken);
        if (!string.Equals(shared.Identity.Id, package.Manifest.PluginId, StringComparison.Ordinal) ||
            !string.Equals(shared.Identity.Version, package.Module.Version.ToString(), StringComparison.Ordinal))
        {
            diagnostics.Add(new SandboxDiagnostic(
                "E-POLICY-ID",
                "Shared capability policy identity must match the plugin manifest."));
        }

        if (!Capabilities.CapabilityAuthorizer.Authorize(shared, session, "kernel.install",
                package.Manifest.PluginId, "install", DateTimeOffset.UtcNow).Allowed ||
            !Kernel.InstalledKernelPermissions.CanExecute(shared, session, package.Manifest))
        {
            diagnostics.Add(new SandboxDiagnostic("E-POLICY-CAP", "shared policy denies installation or execution"));
        }

        foreach (var id in package.Module.CapabilityRequests.Select(request => request.Id)
                     .Union(package.Manifest.RequiredCapabilities, StringComparer.Ordinal))
        {
            if (!Capabilities.CapabilityAuthorizer.AllowsOperation(shared, session, id))
            {
                diagnostics.Add(new SandboxDiagnostic(
                    "E-POLICY-CAP",
                    $"shared capability policy does not authorize '{id}'"));
            }
        }

        if (diagnostics.Count > 0)
        {
            throw new SandboxValidationException(diagnostics);
        }
    }

    private static void ValidatePluginCapabilityRequests(
        SandboxModule module,
        SandboxPolicy installPolicy,
        bool skipNonBindingCapabilities)
    {
        if (module.CapabilityRequests.Count == 0)
        {
            return;
        }

        var now = installPolicy.GrantClock;
        var diagnostics = new List<SandboxDiagnostic>();
        foreach (var request in module.CapabilityRequests)
        {
            if (skipNonBindingCapabilities &&
                PluginManifestCapabilityValidator.IsKnownNonBindingCapability(request.Id))
            {
                continue;
            }

            if (!installPolicy.GrantsCapability(request.Id, now))
            {
                diagnostics.Add(new SandboxDiagnostic(
                    "E-POLICY-CAP",
                    $"requested capability '{request.Id}' is not granted"));
            }
        }

        if (diagnostics.Count > 0)
        {
            throw new SandboxValidationException(diagnostics);
        }
    }

    private static bool MatchesRequiredCapability(
        string grantId,
        IReadOnlySet<string> requiredCapabilities)
    {
        foreach (var capability in requiredCapabilities)
        {
            if (string.Equals(grantId, capability, StringComparison.Ordinal) ||
                CapabilityPattern.Matches(grantId, capability))
            {
                return true;
            }
        }

        return false;
    }

    private static IEnumerable<string> NonBindingCapabilityRequests(SandboxModule module)
        => module.CapabilityRequests
            .Select(static request => request.Id)
            .Where(PluginManifestCapabilityValidator.IsKnownNonBindingCapability);

    private static void ValidateNonBindingCapabilities(
        PluginManifest manifest,
        SandboxPolicy installPolicy,
        IReadOnlySet<string> nonBindingCapabilities)
    {
        if (nonBindingCapabilities.Count == 0)
        {
            return;
        }

        var diagnostics = new List<SandboxDiagnostic>();
        var declared = new HashSet<string>(manifest.RequiredCapabilities, StringComparer.Ordinal);
        var missing = nonBindingCapabilities
            .Except(declared, StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();
        if (missing.Length > 0)
        {
            diagnostics.Add(new SandboxDiagnostic(
                "DBXK044",
                "Plugin manifest requiredCapabilities do not match verified entrypoint capabilities " +
                $"(missing: {string.Join(", ", missing)})."));
        }

        var now = installPolicy.GrantClock;
        foreach (var capability in nonBindingCapabilities.Order(StringComparer.Ordinal))
        {
            if (!installPolicy.GrantsCapability(capability, now))
            {
                diagnostics.Add(new SandboxDiagnostic(
                    "E-POLICY-CAP",
                    $"required capability '{capability}' is not granted"));
            }
        }

        if (diagnostics.Count > 0)
        {
            throw new SandboxValidationException(diagnostics);
        }
    }
}
