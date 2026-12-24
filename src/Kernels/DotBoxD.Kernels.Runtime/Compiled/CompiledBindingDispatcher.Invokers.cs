using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Sandbox;

namespace DotBoxD.Kernels.Runtime;

internal static partial class CompiledBindingDispatcher
{
    // A framework invoker that takes the call's audit sink explicitly needs no AsyncLocal invocation flow. This
    // must agree with the invoker the Invoke helpers below pick, so both test the same slot property.
    private static bool FlowsAuditAmbiently(BindingCallSlot slot) => slot.ExplicitAuditInvoker is null;

    private static ValueTask<SandboxValue> Invoke(
        SandboxContext context,
        BindingCallSlot slot,
        BindingAuditInvocation auditInvocation,
        SandboxValue arg0,
        CancellationToken cancellationToken)
        => slot.ExplicitAuditInvoker is { } explicitInvoker
            ? explicitInvoker.Invoke(context, arg0, auditInvocation.AuditSink(context), cancellationToken)
            : slot.Descriptor.Invoke.Target is IOneArgumentBindingInvoker invoker
                ? invoker.Invoke(context, arg0, cancellationToken)
                : slot.Descriptor.Invoke(context, [arg0], cancellationToken);

    private static ValueTask<SandboxValue> Invoke(
        SandboxContext context,
        BindingCallSlot slot,
        BindingAuditInvocation auditInvocation,
        SandboxValue arg0,
        SandboxValue arg1,
        CancellationToken cancellationToken)
        => slot.ExplicitAuditInvoker is { } explicitInvoker
            ? explicitInvoker.Invoke(context, arg0, arg1, auditInvocation.AuditSink(context), cancellationToken)
            : slot.Descriptor.Invoke.Target is ITwoArgumentBindingInvoker invoker
                ? invoker.Invoke(context, arg0, arg1, cancellationToken)
                : slot.Descriptor.Invoke(context, new[] { arg0, arg1 }, cancellationToken);
}
