using DotBoxD.Capabilities;
using DotBoxD.Kernels.Model;
using DotBoxD.Plugins.Kernel;

namespace DotBoxD.Plugins;

using DotBoxD.Kernels;

/// <summary>
/// Binds an install to the host-owned identity of the installing session, never to the package.
/// </summary>
internal static class PluginInstallIdentityValidator
{
    public static void Validate(PluginPackage package, SandboxPolicy policy, CapabilitySession? session)
    {
        var diagnostics = new List<SandboxDiagnostic>();
        if (session is not null &&
            !string.Equals(session.Identity.Id, package.Manifest.PluginId, StringComparison.Ordinal))
        {
            diagnostics.Add(new SandboxDiagnostic(
                "E-POLICY-ID",
                "The plugin manifest identity does not match the session's host-assigned identity."));
        }

        if (policy.CapabilityPolicy is { } shared)
        {
            ValidateShared(package, shared, session, diagnostics);
        }

        if (diagnostics.Count > 0)
        {
            throw new SandboxValidationException(diagnostics);
        }
    }

    private static void ValidateShared(
        PluginPackage package,
        CapabilityPolicy shared,
        CapabilitySession? session,
        List<SandboxDiagnostic> diagnostics)
    {
        if (session is null)
        {
            diagnostics.Add(new SandboxDiagnostic(
                "E-POLICY-SESSION",
                "A shared capability policy requires a PluginSession bound to a host capability session."));
            return;
        }

        if (!MatchesPackage(shared.Identity, package) || !CapabilityAuthorizer.IsCurrent(shared, session))
        {
            diagnostics.Add(new SandboxDiagnostic(
                "E-POLICY-ID",
                "Shared capability policy identity must match the session identity and the plugin manifest."));
            return;
        }

        if (!CapabilityAuthorizer.Authorize(shared, session, "kernel.install",
                session.Identity.Id, "install", DateTimeOffset.UtcNow).Allowed ||
            !InstalledKernelPermissions.CanExecute(shared, session, package.Manifest))
        {
            diagnostics.Add(new SandboxDiagnostic("E-POLICY-CAP", "shared policy denies installation or execution"));
        }

        foreach (var id in package.Module.CapabilityRequests.Select(request => request.Id)
                     .Union(package.Manifest.RequiredCapabilities, StringComparer.Ordinal))
        {
            if (!CapabilityAuthorizer.AllowsOperation(shared, session, id))
            {
                diagnostics.Add(new SandboxDiagnostic(
                    "E-POLICY-CAP",
                    $"shared capability policy does not authorize '{id}'"));
            }
        }
    }

    internal static bool MatchesPackage(PluginIdentity identity, PluginPackage package)
        => string.Equals(identity.Id, package.Manifest.PluginId, StringComparison.Ordinal) &&
           string.Equals(identity.Version, package.Module.Version?.ToString(), StringComparison.Ordinal);
}
