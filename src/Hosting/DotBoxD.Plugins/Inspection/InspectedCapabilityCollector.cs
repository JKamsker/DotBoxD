using System.Globalization;
using DotBoxD.Capabilities;
using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Policies;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Kernels.Validation.Model;

namespace DotBoxD.Plugins.Inspection;

internal static class InspectedCapabilityCollector
{
    public static IReadOnlyList<InspectedCapability> Collect(
        SandboxModule module,
        SandboxPolicy policy,
        CapabilitySession? session,
        ModuleValidationResult validation,
        IReadOnlyList<BindingSignature> bindings,
        IReadOnlyCollection<string> manifestCapabilities)
    {
        var requested = Ids(module.CapabilityRequests.Select(request => request?.Id));
        var required = Ids(validation.RequiredCapabilities.Concat(manifestCapabilities));
        var users = BindingsByCapability(bindings);
        required.UnionWith(users.Keys);

        // One clock for the whole report, as validation uses. Shared grants always expire on the host clock.
        var policyNow = policy.GrantClock;
        var hostNow = DateTimeOffset.UtcNow;
        return requested.Union(required, StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .Select(id => new InspectedCapability(
                Explain(policy, session, id, policyNow, hostNow),
                requested.Contains(id),
                required.Contains(id),
                users.TryGetValue(id, out var ids) ? ids.AsReadOnly() : []))
            .ToArray()
            .AsReadOnly();
    }

    private static CapabilityExplanation Explain(
        SandboxPolicy policy,
        CapabilitySession? session,
        string id,
        DateTimeOffset policyNow,
        DateTimeOffset hostNow)
    {
        if (!policy.GrantsCapability(id, policyNow))
        {
            return ExplainMissingGrant(policy, id);
        }

        return policy.CapabilityPolicy is { } shared
            ? CapabilityAuthorizer.Explain(shared, session, id, resource: null, action: null, hostNow)
            : new CapabilityExplanation(
                id, true, CapabilityDenialReason.None, "An active grant covers this capability; its parameters still limit each call.");
    }

    private static CapabilityExplanation ExplainMissingGrant(SandboxPolicy policy, string id)
    {
        // The policy just reported no active grant, so any grant that covers the id has expired.
        var expired = policy.Grants
            .Where(grant => grant?.Id is not null && CapabilityPattern.Matches(grant.Id, id))
            .Max(grant => grant.ExpiresAt);
        return expired is { } expiry
            ? new CapabilityExplanation(
                id,
                false,
                CapabilityDenialReason.GrantExpired,
                $"The policy's grant for '{id}' expired at {expiry.ToString("O", CultureInfo.InvariantCulture)}.")
            : new CapabilityExplanation(
                id, false, CapabilityDenialReason.NotGranted, $"Policy '{policy.PolicyId}' has no grant that covers '{id}'.");
    }

    private static SortedDictionary<string, List<string>> BindingsByCapability(IReadOnlyList<BindingSignature> bindings)
    {
        var users = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var binding in bindings)
        {
            if (binding.RequiredCapability is { } capability)
            {
                Add(users, capability, binding.Id);
            }

            if ((binding.IsAsync || (binding.Effects & SandboxEffect.Concurrency) != 0) &&
                binding.RequiredCapability != RuntimeCapabilityIds.Async)
            {
                Add(users, RuntimeCapabilityIds.Async, binding.Id);
            }
        }

        return users;
    }

    private static void Add(SortedDictionary<string, List<string>> users, string capability, string binding)
    {
        if (!users.TryGetValue(capability, out var ids))
        {
            users.Add(capability, ids = []);
        }

        ids.Add(binding);
    }

    private static HashSet<string> Ids(IEnumerable<string?> ids)
        => ids.OfType<string>().Where(id => !string.IsNullOrWhiteSpace(id)).ToHashSet(StringComparer.Ordinal);
}
