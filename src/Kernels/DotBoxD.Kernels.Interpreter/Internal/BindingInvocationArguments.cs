using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Sandbox;

namespace DotBoxD.Kernels.Interpreter.Internal;

/// <summary>
/// The arguments of one interpreter binding call in the shape the binding's invoker takes, so a one- or two-argument
/// call reaches a framework invoker without an argument list.
/// </summary>
internal readonly struct BindingInvocationArguments
{
    // List and Triple are mutually exclusive shapes, so this slot holds either the
    // retainable public argument list or arg2 without growing the three-reference carrier.
    private readonly object? _listOrArg2;
    private readonly SandboxValue? _arg0;
    private readonly SandboxValue? _arg1;
    private readonly InvocationShape _shape;

    private BindingInvocationArguments(
        object? listOrArg2,
        SandboxValue? arg0,
        SandboxValue? arg1,
        InvocationShape shape)
    {
        _listOrArg2 = listOrArg2;
        _arg0 = arg0;
        _arg1 = arg1;
        _shape = shape;
    }

    public static BindingInvocationArguments FromList(IReadOnlyList<SandboxValue> args)
        => new(args, null, null, InvocationShape.List);

    public static BindingInvocationArguments FromSingle(SandboxValue arg0)
        => new(null, arg0, null, InvocationShape.Single);

    public static BindingInvocationArguments FromPair(SandboxValue arg0, SandboxValue arg1)
        => new(null, arg0, arg1, InvocationShape.Pair);

    public static BindingInvocationArguments FromTriple(
        SandboxValue arg0,
        SandboxValue arg1,
        SandboxValue arg2)
        => new(arg2, arg0, arg1, InvocationShape.Triple);

    // Framework invokers that take the call's audit sink explicitly need no AsyncLocal invocation flow; this
    // must agree with the invoker Invoke picks for the same shape.
    public bool FlowsAuditAmbiently(BindingDescriptor descriptor)
        => _shape is not (InvocationShape.Single or InvocationShape.Pair) ||
           descriptor.Invoke.Target is not IExplicitAuditBindingInvoker;

    public ValueTask<SandboxValue> Invoke(
        SandboxContext context,
        BindingDescriptor descriptor,
        BindingAuditInvocation auditInvocation,
        CancellationToken cancellationToken)
        => FlowsAuditAmbiently(descriptor)
            ? InvokeAmbient(context, descriptor, cancellationToken)
            : InvokeExplicit(
                (IExplicitAuditBindingInvoker)descriptor.Invoke.Target!,
                context,
                auditInvocation.AuditSink(context),
                cancellationToken);

    private ValueTask<SandboxValue> InvokeExplicit(
        IExplicitAuditBindingInvoker invoker,
        SandboxContext context,
        IAuditSink audit,
        CancellationToken cancellationToken)
        => _shape == InvocationShape.Single
            ? invoker.Invoke(context, _arg0!, audit, cancellationToken)
            : invoker.Invoke(context, _arg0!, _arg1!, audit, cancellationToken);

    private ValueTask<SandboxValue> InvokeAmbient(
        SandboxContext context,
        BindingDescriptor descriptor,
        CancellationToken cancellationToken)
        => _shape switch
        {
            InvocationShape.Single when descriptor.Invoke.Target is IOneArgumentBindingInvoker invoker =>
                invoker.Invoke(context, _arg0!, cancellationToken),
            InvocationShape.Pair when descriptor.Invoke.Target is ITwoArgumentBindingInvoker invoker =>
                invoker.Invoke(context, _arg0!, _arg1!, cancellationToken),
            InvocationShape.Single => descriptor.Invoke(context, [_arg0!], cancellationToken),
            InvocationShape.Pair => descriptor.Invoke(context, [_arg0!, _arg1!], cancellationToken),
            InvocationShape.Triple => InvokeTriple(context, descriptor, cancellationToken),
            _ => descriptor.Invoke(
                context,
                (IReadOnlyList<SandboxValue>)_listOrArg2!,
                cancellationToken)
        };

    private ValueTask<SandboxValue> InvokeTriple(
        SandboxContext context,
        BindingDescriptor descriptor,
        CancellationToken cancellationToken)
    {
        var arg2 = (SandboxValue)_listOrArg2!;
        return descriptor.Invoke.Target is IThreeArgumentBindingInvoker invoker
            ? invoker.Invoke(context, _arg0!, _arg1!, arg2, cancellationToken)
            : descriptor.Invoke(
                context,
                new[] { _arg0!, _arg1!, arg2 },
                cancellationToken);
    }
}

internal enum InvocationShape : byte
{
    List,
    Single,
    Pair,
    Triple
}
