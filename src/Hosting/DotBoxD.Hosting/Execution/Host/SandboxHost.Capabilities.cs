using System.Collections.Concurrent;
using DotBoxD.Kernels.Policies;
using DotBoxD.Kernels.Runtime;

namespace DotBoxD.Hosting.Execution;

public sealed partial class SandboxHost
{
    private ConcurrentDictionary<string, RevokedCapability>? _revokedCapabilities;

    internal Kernels.Bindings.BindingRegistry Bindings => _bindings;

    public void RevokeCapability(string capabilityId, string reason = "")
    {
        ThrowIfDisposed();
        ValidateCapabilityId(capabilityId);
        var revokedCapabilities = LazyInitializer.EnsureInitialized(
            ref _revokedCapabilities, static () => new(StringComparer.Ordinal));
        revokedCapabilities[capabilityId] = new RevokedCapability(
            capabilityId,
            SanitizeReason(reason),
            DateTimeOffset.UtcNow);
    }

    private bool TryGetRevokedCapability(
        ExecutionPlan plan,
        string entrypoint,
        out RevokedCapability revoked)
    {
        var revokedCapabilities = Volatile.Read(ref _revokedCapabilities);
        if (revokedCapabilities is null || revokedCapabilities.IsEmpty)
        {
            revoked = null!;
            return false;
        }

        var requiredCapabilities = plan.GetEntrypointMetadata(entrypoint).RequiredCapabilities;
        for (var i = 0; i < requiredCapabilities.Count; i++)
        {
            if (revokedCapabilities.TryGetValue(requiredCapabilities[i], out revoked!))
            {
                return true;
            }
        }

        foreach (var entry in revokedCapabilities)
        {
            var revokedCapability = entry.Value;
            if (!CapabilityPattern.IsWildcard(revokedCapability.Id))
            {
                continue;
            }

            for (var i = 0; i < requiredCapabilities.Count; i++)
            {
                if (CapabilityPattern.Matches(revokedCapability.Id, requiredCapabilities[i]))
                {
                    revoked = revokedCapability;
                    return true;
                }
            }
        }

        revoked = null!;
        return false;
    }

    private bool TryGetCapabilityDenial(
        ExecutionPlan plan,
        string entrypoint,
        SandboxExecutionOptions options,
        out CapabilityDenial denial)
    {
        if (TryGetRevokedCapability(plan, entrypoint, out var revoked))
        {
            denial = new RevokedCapabilityDenial(revoked);
            return true;
        }

        var now = plan.Policy.GrantClock;
        var shared = plan.Policy.CapabilityPolicy;
        if (shared is not null && (!DotBoxD.Capabilities.CapabilityAuthorizer.IsCurrent(shared, options.CapabilitySession) ||
            shared.Identity != plan.Policy.PluginIdentity || shared.Version != plan.Policy.PolicyVersion))
        {
            denial = new UnavailableCapabilityDenial(new UnavailableCapability("kernel.session", now));
            return true;
        }

        var requiredCapabilities = plan.GetEntrypointMetadata(entrypoint).RequiredCapabilities;
        for (var i = 0; i < requiredCapabilities.Count; i++)
        {
            var capabilityId = requiredCapabilities[i];
            if (!plan.Policy.GrantsCapability(capabilityId, now) ||
                (shared is not null && !DotBoxD.Capabilities.CapabilityAuthorizer.AllowsOperation(
                    shared, options.CapabilitySession!, capabilityId)))
            {
                denial = new UnavailableCapabilityDenial(new UnavailableCapability(capabilityId, now));
                return true;
            }
        }

        denial = null!;
        return false;
    }

    private static bool EntrypointHasAsyncBinding(ExecutionPlan plan, string entrypoint)
        => plan.GetEntrypointMetadata(entrypoint).HasAsyncBinding;

    private static bool EntrypointHasHostBinding(ExecutionPlan plan, string entrypoint)
        => plan.GetEntrypointMetadata(entrypoint).HasHostBinding;

    private static bool ShouldUseCompiledAsyncWorker(ExecutionPlan plan, string entrypoint)
        => plan.Policy.GrantsCapability(RuntimeCapabilityIds.Async) &&
           EntrypointHasAsyncBinding(plan, entrypoint);

    private static bool ShouldUseCompiledInlineAwaitPump(ExecutionPlan plan, string entrypoint)
        => plan.Policy.GrantsCapability(RuntimeCapabilityIds.Async) &&
           !EntrypointHasAsyncBinding(plan, entrypoint) &&
           EntrypointHasHostBinding(plan, entrypoint);

    private static void ValidateCapabilityId(string capabilityId)
    {
        if (string.IsNullOrWhiteSpace(capabilityId) ||
            capabilityId.Any(char.IsControl))
        {
            throw new ArgumentException(
                "capability id must be non-empty and must not contain control characters",
                nameof(capabilityId));
        }
    }

    private static string SanitizeReason(string reason)
    {
        var trimmed = reason.Trim();
        if (trimmed.Length == 0)
        {
            return "revoked by host";
        }

        var sanitized = new string(trimmed
            .Select(c => char.IsControl(c) ? ' ' : c)
            .ToArray());
        sanitized = AuditTextSanitizer.SanitizeAndRedact(sanitized);
        return sanitized.Length <= 256 ? sanitized : sanitized[..256];
    }

    private sealed record RevokedCapability(string Id, string Reason, DateTimeOffset RevokedAt);

    private sealed record UnavailableCapability(string Id, DateTimeOffset CheckedAt);

    private abstract record CapabilityDenial;

    private sealed record RevokedCapabilityDenial(RevokedCapability Revoked) : CapabilityDenial;

    private sealed record UnavailableCapabilityDenial(UnavailableCapability Unavailable) : CapabilityDenial;
}
