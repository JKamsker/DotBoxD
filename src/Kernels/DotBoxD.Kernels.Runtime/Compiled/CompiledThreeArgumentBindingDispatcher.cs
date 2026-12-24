using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Sandbox;

namespace DotBoxD.Kernels.Runtime;

internal static class CompiledThreeArgumentBindingDispatcher
{
    public static SandboxValue CallBinding(
        SandboxContext context,
        string id,
        SandboxValue arg0,
        SandboxValue arg1,
        SandboxValue arg2)
    {
        var slot = context.GetBindingSlot(id);
        var descriptor = slot.Descriptor;
        using var grantClock = context.BeginBindingGrantClockScope();
        using var auditInvocation = context.BeginBindingAuditInvocation(descriptor);
        var timeout = default(BindingWallTimeTokenLease);
        try
        {
            CompiledBindingDispatcher.ValidateArguments(descriptor, arg0, arg1, arg2);
            context.AdmitBindingCall(slot);
            timeout = context.CreateBindingWallTimeToken();
            using var returnCredits = context.BeginBindingReturnCreditScope(descriptor.ReturnType);
            var pending = descriptor.Invoke.Target is IThreeArgumentBindingInvoker fastInvoker
                ? fastInvoker.Invoke(context, arg0, arg1, arg2, timeout.Token)
                : descriptor.Invoke(context, new[] { arg0, arg1, arg2 }, timeout.Token);
            return CompiledBindingDispatcher.CompleteCall(context, slot, auditInvocation, pending, timeout.Token);
        }
        catch (Exception exception)
        {
            if (BindingCallFailures.Resolve(context, descriptor, auditInvocation, timeout, exception) is { } error)
            {
                throw error;
            }

            throw;
        }
    }
}
