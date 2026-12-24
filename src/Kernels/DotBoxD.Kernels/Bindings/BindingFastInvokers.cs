using DotBoxD.Kernels.Sandbox;

namespace DotBoxD.Kernels.Bindings;

internal interface IOneArgumentBindingInvoker
{
    ValueTask<SandboxValue> Invoke(
        SandboxContext context,
        SandboxValue arg0,
        CancellationToken cancellationToken);
}

internal interface ITwoArgumentBindingInvoker
{
    ValueTask<SandboxValue> Invoke(
        SandboxContext context,
        SandboxValue arg0,
        SandboxValue arg1,
        CancellationToken cancellationToken);
}

internal interface IThreeArgumentBindingInvoker
{
    ValueTask<SandboxValue> Invoke(
        SandboxContext context,
        SandboxValue arg0,
        SandboxValue arg1,
        SandboxValue arg2,
        CancellationToken cancellationToken);
}

/// <summary>
/// A framework invoker that writes the call's required audit only to the sink it is handed, never to the ambient
/// <see cref="SandboxContext.Audit"/>, on every path including an arity mismatch. The dispatchers then hand it the
/// invocation's sink directly instead of flowing the invocation through an AsyncLocal on every call; the recorded
/// events, their order and the suppression of late writes after the call ended are the same.
/// <para>
/// After its host call returned, the invoker calls <see cref="SandboxContext.Checkpoint"/> before it writes the audit,
/// runs no host code after that write, and never uses the sink once its task has completed. A dispatcher relies on
/// that to neither repeat the deadline check nor lock the sink for a call that completed synchronously.
/// </para>
/// </summary>
internal interface IExplicitAuditBindingInvoker
{
    ValueTask<SandboxValue> Invoke(
        SandboxContext context,
        SandboxValue arg0,
        IAuditSink audit,
        CancellationToken cancellationToken);

    ValueTask<SandboxValue> Invoke(
        SandboxContext context,
        SandboxValue arg0,
        SandboxValue arg1,
        IAuditSink audit,
        CancellationToken cancellationToken);
}
