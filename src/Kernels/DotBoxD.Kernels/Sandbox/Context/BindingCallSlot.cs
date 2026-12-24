using System.Collections.Frozen;
using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Sandbox.Values;

namespace DotBoxD.Kernels.Sandbox;

/// <summary>
/// What one <see cref="SandboxContext"/> has resolved about one of its registered bindings, so a repeated call does
/// not look it up again. A slot is an immutable snapshot of the context's own immutable parts (registry, policy,
/// allowed-binding set) and belongs to that context alone; the context drops its slots when a run ends, so a pooled
/// context starts every run without any. Everything that can change during a run (host-call counts, fuel,
/// cancellation, deadlines, expiring or shared grants) stays out of it and is checked on every call.
/// </summary>
internal sealed class BindingCallSlot
{
    public BindingCallSlot(SandboxPolicy policy, IReadOnlySet<string>? allowedBindingIds, BindingDescriptor descriptor)
    {
        Descriptor = descriptor;
        Parameters = [.. descriptor.Parameters];
        ExplicitAuditInvoker = descriptor.Invoke.Target as IExplicitAuditBindingInvoker;
        ReturnPlan = descriptor.ReturnType.Arguments.Count > 0
            ? SandboxFlatTypeShapePlan.For(descriptor.ReturnType)
            : null;

        var grantsAreFixed = policy.CapabilityPolicy is null && !policy.HasExpiringGrants;
        IsAdmitted = grantsAreFixed && IsAllowed(allowedBindingIds, descriptor) && IsGranted(policy, descriptor.RequiredCapability);
        IsAsyncAdmitted = !descriptor.IsAsync || (grantsAreFixed && IsGranted(policy, RuntimeCapabilityIds.Async));
        ResolvedInvoker = IsAdmitted && IsAsyncAdmitted && !ReferenceEquals(descriptor.ReturnType, SandboxType.String)
            ? ExplicitAuditInvoker
            : null;
    }

    public BindingDescriptor Descriptor { get; }

    /// <summary>The descriptor's parameter types.</summary>
    public SandboxType[] Parameters { get; }

    /// <summary>
    /// The plan references the binding and the policy grants its capability, and neither can change in this context:
    /// the reference set is immutable, no grant has an expiry, and no shared capability policy applies. When
    /// <see langword="false"/> (denied, or a grant that can expire or be revoked), every call runs the full checks.
    /// </summary>
    public bool IsAdmitted { get; }

    /// <summary>Whether no call of the binding can fail for a missing async grant, under the same conditions.</summary>
    public bool IsAsyncAdmitted { get; }

    /// <summary>The framework invoker that takes one or two arguments and the call's audit sink, if it is one.</summary>
    public IExplicitAuditBindingInvoker? ExplicitAuditInvoker { get; }

    /// <summary>
    /// <see cref="ExplicitAuditInvoker"/> when a call needs no per-call scope: the binding is admitted for the whole
    /// run and its return cannot be a string that was charged while the call ran.
    /// </summary>
    public IExplicitAuditBindingInvoker? ResolvedInvoker { get; }

    /// <summary>The prepared measurement of the binding's list, map or record return type; null for a scalar.</summary>
    public SandboxFlatTypeShapePlan? ReturnPlan { get; }

    // A host may keep changing the set it passed to the public constructor; the plan's own sets are frozen.
    private static bool IsAllowed(IReadOnlySet<string>? allowedBindingIds, BindingDescriptor descriptor)
        => allowedBindingIds is null || (allowedBindingIds is FrozenSet<string> frozen && frozen.Contains(descriptor.Id));

    // The clock is irrelevant here: the caller has established that no grant has an expiry.
    private static bool IsGranted(SandboxPolicy policy, string? capabilityId)
        => capabilityId is null || policy.GrantsCapability(capabilityId, DateTimeOffset.MinValue);
}

/// <summary>
/// A context's few most recently resolved <see cref="BindingCallSlot"/>s. Emitted code and descriptors pass the same
/// id instance on every call, so a hit is a scan of a few references. Replacing an entry only costs resolving it again.
/// </summary>
internal sealed class BindingCallSlots
{
    private const int Capacity = 8;

    // The key beside each slot is the id instance callers use, which need not be the descriptor's own instance.
    private readonly Entry?[] _entries = new Entry?[Capacity];
    private int _next;

    public BindingCallSlot? Find(string id)
    {
        foreach (var entry in _entries)
        {
            if (entry is null)
            {
                break;
            }

            if (ReferenceEquals(entry.Id, id))
            {
                return entry.Slot;
            }
        }

        return FindEqual(id);
    }

    public BindingCallSlot? Find(BindingDescriptor descriptor)
    {
        foreach (var entry in _entries)
        {
            if (entry is null)
            {
                break;
            }

            if (ReferenceEquals(entry.Slot.Descriptor, descriptor))
            {
                return entry.Slot;
            }
        }

        return null;
    }

    // Entries are immutable and published by one reference write, so a racing host thread can at worst lose an entry.
    public BindingCallSlot Add(string id, BindingCallSlot slot)
    {
        var index = _next;
        _entries[index] = new Entry(id, slot);
        _next = (index + 1) % Capacity;
        return slot;
    }

    private BindingCallSlot? FindEqual(string id)
    {
        foreach (var entry in _entries)
        {
            if (entry is not null && string.Equals(entry.Id, id, StringComparison.Ordinal))
            {
                return entry.Slot;
            }
        }

        return null;
    }

    private sealed record Entry(string Id, BindingCallSlot Slot);
}
