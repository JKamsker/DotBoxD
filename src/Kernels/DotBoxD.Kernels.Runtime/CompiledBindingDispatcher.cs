using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Sandbox;

namespace DotBoxD.Kernels.Runtime;

internal static partial class CompiledBindingDispatcher
{
    [ThreadStatic] private static ICompiledAwaitPump? _pump;

    // Keep the interface-returning signature used by already-built Hosting assemblies.
    internal static IDisposable InstallAwaitPump(ICompiledAwaitPump pump) => EnterAwaitPump(pump);

    internal static AwaitPumpScope EnterAwaitPump(ICompiledAwaitPump pump)
    {
        var previous = _pump;
        _pump = pump;
        return new AwaitPumpScope(previous);
    }

    public static SandboxValue CallBinding(SandboxContext context, string id, SandboxValue[] args)
    {
        var slot = context.GetBindingSlot(id);
        using var grantClock = context.BeginBindingGrantClockScope();
        using var auditInvocation = context.BeginBindingAuditInvocation(slot.Descriptor);
        var timeout = default(BindingWallTimeTokenLease);
        try
        {
            ValidateArguments(slot, args);
            context.AdmitBindingCall(slot);
            timeout = context.CreateBindingWallTimeToken();
            using var returnCredits = context.BeginBindingReturnCreditScope(slot.Descriptor.ReturnType);
            var pending = slot.Descriptor.Invoke(context, args, timeout.Token);
            return CompleteCall(context, slot, auditInvocation, pending, timeout.Token);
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

    public static SandboxValue CallBinding1(SandboxContext context, string id, SandboxValue arg0)
    {
        var slot = context.GetBindingSlot(id);
        if (slot.ResolvedInvoker is { } invoker)
        {
            return CompiledResolvedBindingCalls.Call(context, slot, invoker, arg0);
        }

        using var grantClock = context.BeginBindingGrantClockScope();
        using var auditInvocation = context.BeginBindingAuditInvocation(slot.Descriptor, FlowsAuditAmbiently(slot));
        var timeout = default(BindingWallTimeTokenLease);
        try
        {
            ValidateArguments(slot, arg0);
            context.AdmitBindingCall(slot);
            timeout = context.CreateBindingWallTimeToken();
            using var returnCredits = context.BeginBindingReturnCreditScope(slot.Descriptor.ReturnType);
            var pending = Invoke(context, slot, auditInvocation, arg0, timeout.Token);
            return CompleteCall(context, slot, auditInvocation, pending, timeout.Token);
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

    public static SandboxValue CallBinding2(SandboxContext context, string id, SandboxValue arg0, SandboxValue arg1)
    {
        var slot = context.GetBindingSlot(id);
        if (slot.ResolvedInvoker is { } invoker)
        {
            return CompiledResolvedBindingCalls.Call(context, slot, invoker, arg0, arg1);
        }

        using var grantClock = context.BeginBindingGrantClockScope();
        using var auditInvocation = context.BeginBindingAuditInvocation(slot.Descriptor, FlowsAuditAmbiently(slot));
        var timeout = default(BindingWallTimeTokenLease);
        try
        {
            ValidateArguments(slot, arg0, arg1);
            context.AdmitBindingCall(slot);
            timeout = context.CreateBindingWallTimeToken();
            using var returnCredits = context.BeginBindingReturnCreditScope(slot.Descriptor.ReturnType);
            var pending = Invoke(context, slot, auditInvocation, arg0, arg1, timeout.Token);
            return CompleteCall(context, slot, auditInvocation, pending, timeout.Token);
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

    internal static SandboxValue CompleteCall(
        SandboxContext context,
        BindingCallSlot slot,
        BindingAuditInvocation auditInvocation,
        ValueTask<SandboxValue> pending,
        CancellationToken timeoutToken)
    {
        var value = AwaitBinding(context, pending, timeoutToken);
        context.Checkpoint();
        value = context.ChargeBindingReturn(slot, value);
        context.EnsureRequiredBindingSuccessAudit(slot.Descriptor, auditInvocation);
        return value;
    }

    internal static SandboxValue AwaitBinding(
        SandboxContext context,
        ValueTask<SandboxValue> pending,
        CancellationToken timeoutToken)
    {
        // Synchronous bindings (the common case) complete inline, so read the
        // result directly and avoid allocating a Task<SandboxValue> wrapper.
        if (pending.IsCompleted)
        {
            return pending.GetAwaiter().GetResult();
        }

        if (!context.AsyncEnabled)
        {
            throw new SandboxRuntimeException(new SandboxError(
                SandboxErrorCode.BindingFailure,
                "binding returned a pending result; async capability is not granted"));
        }

        var pump = _pump;
        if (pump is null)
        {
            throw new SandboxRuntimeException(new SandboxError(
                SandboxErrorCode.BindingFailure,
                "async pump is not installed"));
        }

        return pump.RunToCompletion(pending, timeoutToken);
    }

    internal readonly struct AwaitPumpScope(ICompiledAwaitPump? previous) : IDisposable
    {
        public void Dispose()
        {
            _pump = previous;
        }
    }
}

internal interface ICompiledAwaitPump
{
    SandboxValue RunToCompletion(ValueTask<SandboxValue> pending, CancellationToken cancellationToken);
}
