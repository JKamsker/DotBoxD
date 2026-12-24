using System.Collections.Frozen;
using DotBoxD.Capabilities;
using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Runtime;
using DotBoxD.Kernels.Sandbox;

namespace DotBoxD.Kernels.Tests.Runtime.BindingCalls;

/// <summary>
/// A context resolves each binding once per run. These tests pin what that may never do: skip a check whose answer
/// can still change, serve another descriptor, or survive the run or the context it was resolved for.
/// </summary>
public sealed class BindingCallSlotTests
{
    private const string Capability = "test.slots";
    private const string BindingId = "test.slots.read";

    [Fact]
    public void Repeated_calls_reuse_one_slot_for_equal_ids_and_the_descriptor()
    {
        var context = Context(Policy(Capability), [Binding(BindingId)]);

        var slot = context.GetBindingSlot(BindingId);

        Assert.Same(slot, context.GetBindingSlot(new string(BindingId.AsSpan())));
        Assert.Same(slot, context.FindBindingSlot(context.Bindings.GetDescriptor(BindingId)));
        Assert.True(slot.IsAdmitted);
    }

    [Fact]
    public void More_bindings_than_slots_stay_individually_resolved_and_limited()
    {
        var ids = Enumerable.Range(0, 20).Select(i => $"test.slots.b{i}").ToArray();
        var context = Context(Policy(Capability), ids.Select(id => Binding(id, maxCalls: 2)).ToArray());

        for (var round = 0; round < 2; round++)
        {
            foreach (var id in ids)
            {
                Assert.Equal(id, context.GetBindingSlot(id).Descriptor.Id);
                Call(context, id);
            }
        }

        foreach (var id in ids)
        {
            var error = Assert.Throws<SandboxRuntimeException>(() => Call(context, id)).Error;
            Assert.Equal(SandboxErrorCode.QuotaExceeded, error.Code);
            Assert.Equal($"binding call budget exhausted at {id}", error.SafeMessage);
        }
    }

    [Fact]
    public void Foreign_descriptor_with_a_registered_id_is_checked_itself_and_never_served_for_that_id()
    {
        var registered = Binding(BindingId);
        var context = Context(Policy(Capability), [registered]);
        var foreign = Binding(BindingId) with { RequiredCapability = "test.other" };

        var error = Assert.Throws<SandboxRuntimeException>(() => context.ChargeBindingCall(foreign)).Error;

        Assert.Equal(SandboxErrorCode.PermissionDenied, error.Code);
        Assert.Null(context.FindBindingSlot(foreign));
        Assert.Equal(Capability, context.GetBindingSlot(BindingId).Descriptor.RequiredCapability);
    }

    [Fact]
    public void Denied_binding_is_denied_and_audited_on_every_call()
    {
        var calls = 0;
        var audit = new InMemoryAuditSink();
        var context = Context(Policy("test.other"), [Binding(BindingId, onCall: () => calls++)], audit: audit);

        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(SandboxErrorCode.PermissionDenied,
                Assert.Throws<SandboxRuntimeException>(() => Call(context, BindingId)).Error.Code);
        }

        Assert.Equal(0, calls);
        Assert.Equal(3, audit.Events.Count(e => e.Kind == "PolicyDenied"));
        Assert.Equal(3, audit.Events.Count(e => e.BindingId == BindingId && e.ErrorCode == SandboxErrorCode.PermissionDenied));
    }

    [Fact]
    public void Binding_removed_from_a_host_owned_reference_set_is_rejected_on_the_next_call()
    {
        var allowed = new HashSet<string>(StringComparer.Ordinal) { BindingId };
        var context = Context(Policy(Capability), [Binding(BindingId)], allowed);
        Call(context, BindingId);

        allowed.Remove(BindingId);

        Assert.Equal(SandboxErrorCode.ValidationError,
            Assert.Throws<SandboxRuntimeException>(() => Call(context, BindingId)).Error.Code);
    }

    [Fact]
    public void Binding_outside_the_plans_frozen_reference_set_is_rejected()
    {
        var context = Context(Policy(Capability), [Binding(BindingId)], new[] { "test.else" }.ToFrozenSet());

        Assert.False(context.GetBindingSlot(BindingId).IsAdmitted);
        Assert.Equal(SandboxErrorCode.ValidationError,
            Assert.Throws<SandboxRuntimeException>(() => Call(context, BindingId)).Error.Code);
    }

    [Fact]
    public void Grants_that_can_expire_or_be_revoked_are_never_resolved_once()
    {
        var expiring = Policy(Capability);
        expiring = expiring with { Grants = [expiring.Grants[0] with { ExpiresAt = DateTimeOffset.UtcNow.AddDays(1) }] };
        var identity = new PluginIdentity("slots.plugin", "1");
        var shared = Policy(Capability) with
        {
            CapabilityPolicy = new CapabilityPolicy(
                identity, 1, [new DotBoxD.Capabilities.CapabilityRequest(Capability)], [new DotBoxD.Capabilities.CapabilityGrant(Capability)])
        };

        var expiringSlot = Context(expiring, [Binding(BindingId) with { IsAsync = true }]).GetBindingSlot(BindingId);
        var sharedSlot = Context(shared, [Binding(BindingId)]).GetBindingSlot(BindingId);

        Assert.False(expiringSlot.IsAdmitted);
        Assert.False(expiringSlot.IsAsyncAdmitted);
        Assert.False(sharedSlot.IsAdmitted);
    }

    [Fact]
    public void Async_binding_without_the_async_grant_is_charged_then_denied_on_every_call()
    {
        var calls = 0;
        var context = Context(Policy(Capability), [Binding(BindingId, onCall: () => calls++) with { IsAsync = true }]);

        for (var i = 1; i <= 2; i++)
        {
            var error = Assert.Throws<SandboxRuntimeException>(() => Call(context, BindingId)).Error;
            Assert.Equal(SandboxErrorCode.PermissionDenied, error.Code);
            Assert.Equal($"binding '{BindingId}' requires the '{RuntimeCapabilityIds.Async}' capability", error.SafeMessage);
            Assert.Equal(i, context.Budget.HostCalls);
        }

        Assert.Equal(0, calls);
    }

    [Fact]
    public void Recycled_context_resolves_again_and_counts_from_zero()
    {
        var context = Context(Policy(Capability), [Binding(BindingId, maxCalls: 1)]);
        var first = context.GetBindingSlot(BindingId);
        Call(context, BindingId);
        Assert.Throws<SandboxRuntimeException>(() => Call(context, BindingId));

        context.Budget.ResetForReuse();
        context.ResetForCompiledNoAuditReuse();

        Assert.NotSame(first, context.GetBindingSlot(BindingId));
        Call(context, BindingId);
        Assert.Throws<SandboxRuntimeException>(() => Call(context, BindingId));
    }

    [Fact]
    public void Pooled_meter_and_registry_reused_under_another_policy_apply_that_policy()
    {
        // The compiled run-state pool keeps the meter and rebuilds the context; nothing resolved under the first
        // policy may carry over to the second, and back.
        var granted = Policy(Capability);
        var registry = Registry(Binding(BindingId));
        var meter = new ResourceMeter(granted.ResourceLimits);
        for (var i = 0; i < 3; i++)
        {
            using (var allowed = Context(granted, registry, meter))
            {
                Call(allowed, BindingId);
            }

            meter.ResetForReuse();
            using (var denied = Context(Policy("test.other"), registry, meter))
            {
                Assert.Equal(SandboxErrorCode.PermissionDenied,
                    Assert.Throws<SandboxRuntimeException>(() => Call(denied, BindingId)).Error.Code);
            }

            meter.ResetForReuse();
        }
    }

    [Fact]
    public void Disposed_context_does_not_serve_a_resolved_slot()
    {
        var context = Context(Policy(Capability), [Binding(BindingId)]);
        _ = context.GetBindingSlot(BindingId);

        context.Dispose();

        Assert.Throws<ObjectDisposedException>(() => context.GetBindingSlot(BindingId));
    }

    private static void Call(SandboxContext context, string id)
        => Assert.Equal(SandboxValue.FromInt32(7), CompiledRuntime.CallBinding1(context, id, SandboxValue.FromInt32(1)));

    private static SandboxPolicy Policy(string capability)
        => new(
            "slot-test",
            SandboxEffect.Audit,
            [new CapabilityGrant(capability, new Dictionary<string, string>())],
            new ResourceLimits(MaxFuel: 10_000, MaxHostCalls: 100, MaxWallTime: TimeSpan.FromMinutes(1)));

    private static BindingRegistry Registry(params BindingDescriptor[] bindings)
        => new BindingRegistryBuilder().AddRange(bindings).Build();

    private static SandboxContext Context(
        SandboxPolicy policy,
        BindingDescriptor[] bindings,
        IReadOnlySet<string>? allowed = null,
        InMemoryAuditSink? audit = null)
        => Context(policy, Registry(bindings), new ResourceMeter(policy.ResourceLimits), allowed, audit);

    private static SandboxContext Context(
        SandboxPolicy policy,
        BindingRegistry registry,
        ResourceMeter meter,
        IReadOnlySet<string>? allowed = null,
        InMemoryAuditSink? audit = null)
        => new(SandboxRunId.New(), policy, meter, registry, audit ?? new InMemoryAuditSink(), CancellationToken.None, allowed);

    private static BindingDescriptor Binding(string id, int? maxCalls = null, Action? onCall = null)
        => new(
            id,
            SemVersion.One,
            [SandboxType.I32],
            SandboxType.I32,
            SandboxEffect.Cpu | SandboxEffect.HostStateRead,
            Capability,
            new BindingCostModel(1, MaxCallsPerRun: maxCalls),
            AuditLevel.PerResource,
            BindingSafety.ReadOnlyExternal,
            (context, _, _) =>
            {
                onCall?.Invoke();
                var started = DateTimeOffset.UtcNow;
                context.Audit.Write(new SandboxAuditEvent(context.RunId, "BindingCall", started, true,
                    BindingId: id, CapabilityId: Capability, Effect: SandboxEffect.HostStateRead,
                    ResourceId: id, Fields: context.BindingAuditFields("test", started)));
                return ValueTask.FromResult(SandboxValue.FromInt32(7));
            },
            CompiledBinding.RuntimeStub(typeof(CompiledRuntime).FullName!, nameof(CompiledRuntime.CallBinding)),
            GrantValidator: static (_, _) => { });
}
