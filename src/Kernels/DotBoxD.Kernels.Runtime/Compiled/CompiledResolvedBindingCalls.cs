using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Sandbox;

namespace DotBoxD.Kernels.Runtime;

/// <summary>
/// The compiled dispatch of a binding whose slot is fully resolved (<see cref="BindingCallSlot.ResolvedInvoker"/>).
/// It makes the same checks, charges and audit decisions in the same order as <see cref="CompiledBindingDispatcher"/>,
/// but opens none of the per-call scopes, because for these bindings each of them is empty: no grant can expire, so
/// there is no grant clock to freeze; the invoker takes its audit sink explicitly, so nothing flows ambiently; and
/// the return is not a string, so no string credit can apply.
/// </summary>
internal static class CompiledResolvedBindingCalls
{
    public static SandboxValue Call(
        SandboxContext context,
        BindingCallSlot slot,
        IExplicitAuditBindingInvoker invoker,
        SandboxValue arg0)
    {
        var auditInvocation = context.BeginBindingAuditInvocation(slot.Descriptor, flowsAmbiently: false);
        var timeout = default(BindingWallTimeTokenLease);
        try
        {
            CompiledBindingDispatcher.ValidateArguments(slot, arg0);
            context.AdmitBindingCall(slot);
            timeout = context.CreateBindingWallTimeToken();
            var pending = invoker.Invoke(context, arg0, auditInvocation.AuditSink(context), timeout.Token);
            return Complete(context, slot, auditInvocation, pending, timeout.Token);
        }
        catch (Exception exception)
        {
            if (BindingCallFailures.Resolve(context, slot.Descriptor, auditInvocation, timeout, exception) is { } error)
            {
                throw error;
            }

            throw;
        }
    }

    public static SandboxValue Call(
        SandboxContext context,
        BindingCallSlot slot,
        IExplicitAuditBindingInvoker invoker,
        SandboxValue arg0,
        SandboxValue arg1)
    {
        var auditInvocation = context.BeginBindingAuditInvocation(slot.Descriptor, flowsAmbiently: false);
        var timeout = default(BindingWallTimeTokenLease);
        try
        {
            CompiledBindingDispatcher.ValidateArguments(slot, arg0, arg1);
            context.AdmitBindingCall(slot);
            timeout = context.CreateBindingWallTimeToken();
            var pending = invoker.Invoke(context, arg0, arg1, auditInvocation.AuditSink(context), timeout.Token);
            return Complete(context, slot, auditInvocation, pending, timeout.Token);
        }
        catch (Exception exception)
        {
            if (BindingCallFailures.Resolve(context, slot.Descriptor, auditInvocation, timeout, exception) is { } error)
            {
                throw error;
            }

            throw;
        }
    }

    private static SandboxValue Complete(
        SandboxContext context,
        BindingCallSlot slot,
        BindingAuditInvocation auditInvocation,
        ValueTask<SandboxValue> pending,
        CancellationToken timeoutToken)
    {
        // A custom audit sink is host code that ran after the invoker's own checks, and a pending call has yet to
        // finish: both need every check that follows a call.
        if (auditInvocation.Sink is not { } sink || !pending.IsCompleted)
        {
            return CompiledBindingDispatcher.CompleteCall(context, slot, auditInvocation, pending, timeoutToken);
        }

        // The invoker checked cancellation and the deadline after its host call returned, before it wrote the audit
        // (see IExplicitAuditBindingInvoker), and only the framework's in-memory append ran since. The deadline is
        // therefore not read again; cancellation is, as the first step of measuring the return.
        var value = context.ChargeBindingReturn(slot, pending.GetAwaiter().GetResult());
        if (!sink.TrySealCompletedCall())
        {
            context.EnsureRequiredBindingSuccessAudit(slot.Descriptor, auditInvocation);
        }

        return value;
    }
}
