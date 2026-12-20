using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Plugins.Runtime.Rpc;

namespace DotBoxD.Hosting.Execution;

/// <summary>
/// Invokes one host-service method binding. Besides the general argument-list entry point it implements the
/// runtime's one- and two-argument invoker shapes, so compiled kernels and the interpreter can call it without
/// building an argument list, and a call that completes synchronously returns without an async state machine or a
/// boxed task. For plain scalar parameters those entry points read the arguments straight from their sandbox values
/// (see <see cref="HostServiceCallTarget.TypedInvoker"/>) instead of building an object array. Checks, marshalling
/// and auditing are the same on every path.
/// </summary>
internal sealed class HostServiceMethodInvoker : IOneArgumentBindingInvoker, ITwoArgumentBindingInvoker
{
    private readonly HostServiceCapabilityScope _scope;
    private readonly SandboxEffect _effects;
    private readonly HostServiceCallTarget _callTarget;
    private readonly object _target;
    private readonly Func<object?, SandboxValue>? _marshalReturn;

    public HostServiceMethodInvoker(
        HostServiceCapabilityScope scope,
        SandboxEffect effects,
        HostServiceCallTarget callTarget,
        object target,
        Type? payloadType)
    {
        _scope = scope;
        _effects = effects;
        _callTarget = callTarget;
        _target = target;
        _marshalReturn = payloadType is null ? null : KernelRpcMarshaller.OutboundConverterFor(payloadType);
    }

    public ValueTask<SandboxValue> Invoke(
        SandboxContext context,
        IReadOnlyList<SandboxValue> args,
        CancellationToken cancellationToken)
    {
        try
        {
            var startedAt = Begin(context, cancellationToken);
            var values = HostServiceBindingFactory.ConvertArguments(_callTarget.ParameterTypes, args, startIndex: 0);
            return Call(context, values, startedAt, cancellationToken);
        }
        catch (Exception ex)
        {
            return ValueTask.FromException<SandboxValue>(ex);
        }
    }

    public ValueTask<SandboxValue> Invoke(SandboxContext context, SandboxValue arg0, CancellationToken cancellationToken)
    {
        var parameterTypes = _callTarget.ParameterTypes;
        if (parameterTypes.Length != 1)
        {
            return Invoke(context, [arg0], cancellationToken);
        }

        try
        {
            var startedAt = Begin(context, cancellationToken);
            if (_callTarget.TypedInvoker is HostServiceCallTarget.TypedCompletedInvoker1 typed)
            {
                var completed = typed(_target, arg0, out var result);
                return Finish(context, completed, result, FirstArgument(arg0), startedAt, cancellationToken);
            }

            object?[] values = [KernelRpcMarshaller.FromSandboxValue(arg0, parameterTypes[0])];
            return Call(context, values, startedAt, cancellationToken);
        }
        catch (Exception ex)
        {
            return ValueTask.FromException<SandboxValue>(ex);
        }
    }

    public ValueTask<SandboxValue> Invoke(
        SandboxContext context,
        SandboxValue arg0,
        SandboxValue arg1,
        CancellationToken cancellationToken)
    {
        var parameterTypes = _callTarget.ParameterTypes;
        if (parameterTypes.Length != 2)
        {
            return Invoke(context, [arg0, arg1], cancellationToken);
        }

        try
        {
            var startedAt = Begin(context, cancellationToken);
            if (_callTarget.TypedInvoker is HostServiceCallTarget.TypedCompletedInvoker2 typed)
            {
                var completed = typed(_target, arg0, arg1, out var result);
                return Finish(context, completed, result, FirstArgument(arg0), startedAt, cancellationToken);
            }

            object?[] values =
            [
                KernelRpcMarshaller.FromSandboxValue(arg0, parameterTypes[0]),
                KernelRpcMarshaller.FromSandboxValue(arg1, parameterTypes[1])
            ];
            return Call(context, values, startedAt, cancellationToken);
        }
        catch (Exception ex)
        {
            return ValueTask.FromException<SandboxValue>(ex);
        }
    }

    private DateTimeOffset Begin(SandboxContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var startedAt = DateTimeOffset.UtcNow;
        HostServiceBindingFactory.RequireSharedMethod(context, _scope.CapabilityId, _scope.Resource, _scope.Action);
        return startedAt;
    }

    private ValueTask<SandboxValue> Call(
        SandboxContext context,
        object?[] values,
        DateTimeOffset startedAt,
        CancellationToken cancellationToken)
    {
        var completed = _callTarget.TryInvokeCompleted(_target, values, out var result);
        return Finish(context, completed, result, values.Length > 0 ? values[0] : null, startedAt, cancellationToken);
    }

    private ValueTask<SandboxValue> Finish(
        SandboxContext context,
        bool completed,
        object? result,
        object? firstArgument,
        DateTimeOffset startedAt,
        CancellationToken cancellationToken)
        => completed
            ? new ValueTask<SandboxValue>(Complete(context, result, firstArgument, startedAt))
            : CallAsync(context, result, firstArgument, startedAt, cancellationToken);

    // The audit records the first argument as the CLR value the method received; only a string changes the record.
    private object? FirstArgument(SandboxValue arg0)
        => arg0 is StringValue text && _callTarget.ParameterTypes[0] == typeof(string)
            ? text.Value
            : KernelRpcMarshaller.FromSandboxValue(arg0, _callTarget.ParameterTypes[0]);

    private async ValueTask<SandboxValue> CallAsync(
        SandboxContext context,
        object? pending,
        object? firstArgument,
        DateTimeOffset startedAt,
        CancellationToken cancellationToken)
    {
        var payload = await _callTarget.ReadReturnAsync(pending, cancellationToken).ConfigureAwait(false);
        return Complete(context, payload, firstArgument, startedAt);
    }

    private SandboxValue Complete(SandboxContext context, object? payload, object? firstArgument, DateTimeOffset startedAt)
    {
        var value = _marshalReturn is null ? SandboxValue.Unit : _marshalReturn(payload);
        HostServiceBindingFactory.WriteAudit(
            context,
            _scope.BindingId,
            _scope.RequiredCapability,
            _effects,
            startedAt,
            firstArgument);
        return value;
    }
}
