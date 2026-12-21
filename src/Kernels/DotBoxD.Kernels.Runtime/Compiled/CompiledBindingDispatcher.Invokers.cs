using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Sandbox;

namespace DotBoxD.Kernels.Runtime;

internal static partial class CompiledBindingDispatcher
{
    // A framework invoker that takes the call's audit sink explicitly needs no AsyncLocal invocation flow. This
    // must agree with the invoker the Invoke helpers below pick, so both test the same interface.
    private static bool FlowsAuditAmbiently(BindingDescriptor descriptor)
        => descriptor.Invoke.Target is not IExplicitAuditBindingInvoker;

    private static ValueTask<SandboxValue> Invoke(
        SandboxContext context,
        BindingDescriptor descriptor,
        BindingAuditInvocation auditInvocation,
        SandboxValue arg0,
        CancellationToken cancellationToken)
        => descriptor.Invoke.Target switch
        {
            IExplicitAuditBindingInvoker invoker =>
                invoker.Invoke(context, arg0, auditInvocation.AuditSink(context), cancellationToken),
            IOneArgumentBindingInvoker invoker => invoker.Invoke(context, arg0, cancellationToken),
            _ => descriptor.Invoke(context, [arg0], cancellationToken)
        };

    private static ValueTask<SandboxValue> Invoke(
        SandboxContext context,
        BindingDescriptor descriptor,
        BindingAuditInvocation auditInvocation,
        SandboxValue arg0,
        SandboxValue arg1,
        CancellationToken cancellationToken)
        => descriptor.Invoke.Target switch
        {
            IExplicitAuditBindingInvoker invoker =>
                invoker.Invoke(context, arg0, arg1, auditInvocation.AuditSink(context), cancellationToken),
            ITwoArgumentBindingInvoker invoker => invoker.Invoke(context, arg0, arg1, cancellationToken),
            _ => descriptor.Invoke(context, new[] { arg0, arg1 }, cancellationToken)
        };
}
