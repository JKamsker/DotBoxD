using System.Reflection;
using LinqExpression = System.Linq.Expressions.Expression;

namespace DotBoxD.Hosting.Execution;

internal sealed partial class HostServiceCallTarget
{
    // Returns true with the payload when the call completed successfully and synchronously; otherwise returns false
    // with the raw return value, which ReadReturnAsync then awaits.
    private delegate bool CompletedInvoker(object? target, object?[] arguments, out object? result);

    /// <summary>
    /// Invokes the method without boxing a synchronously completed task. Returns <see langword="true"/> and the
    /// payload (null for no payload) when the call already completed successfully; otherwise returns
    /// <see langword="false"/> and the raw return value for <see cref="ReadReturnAsync"/>.
    /// </summary>
    public bool TryInvokeCompleted(object? target, object?[] arguments, out object? result)
    {
        if (_invokeCompleted is not null)
        {
            return _invokeCompleted(target, arguments, out result);
        }

        result = _invoke(target, arguments);
        return false;
    }

    private static CompletedInvoker? CreateCompletedInvoker(MethodInfo method)
    {
        try
        {
            var target = LinqExpression.Parameter(typeof(object), "target");
            var arguments = LinqExpression.Parameter(typeof(object?[]), "arguments");
            var result = LinqExpression.Parameter(typeof(object).MakeByRefType(), "result");
            var parameters = method.GetParameters();
            var callArguments = new LinqExpression[parameters.Length];
            for (var i = 0; i < parameters.Length; i++)
            {
                var value = LinqExpression.ArrayIndex(arguments, LinqExpression.Constant(i));
                callArguments[i] = LinqExpression.Convert(value, parameters[i].ParameterType);
            }

            var instance = method.IsStatic ? null : LinqExpression.Convert(target, method.DeclaringType!);
            var call = LinqExpression.Call(instance, method, callArguments);
            return LinqExpression.Lambda<CompletedInvoker>(CompletedBody(call, method.ReturnType, result), target, arguments, result)
                .Compile();
        }
        catch (ArgumentException)
        {
            return null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private static LinqExpression CompletedBody(LinqExpression call, Type returnType, LinqExpression result)
    {
        var completed = LinqExpression.Constant(true);
        var none = LinqExpression.Constant(null, typeof(object));
        if (returnType == typeof(void))
        {
            return LinqExpression.Block(call, LinqExpression.Assign(result, none), completed);
        }

        if (!IsTaskLike(returnType))
        {
            return LinqExpression.Block(LinqExpression.Assign(result, LinqExpression.Convert(call, typeof(object))), completed);
        }

        var task = LinqExpression.Variable(returnType, "task");
        // A ValueTask must be consumed exactly once: read its result through the awaiter even when there is none.
        LinqExpression payload = returnType.IsGenericType
            ? LinqExpression.Convert(LinqExpression.Property(task, "Result"), typeof(object))
            : returnType == typeof(ValueTask)
                ? LinqExpression.Block(
                    LinqExpression.Call(LinqExpression.Call(task, nameof(ValueTask.GetAwaiter), null), "GetResult", null),
                    none)
                : none;
        return LinqExpression.Block(
            [task],
            LinqExpression.Assign(task, call),
            LinqExpression.Condition(
                LinqExpression.Property(task, nameof(Task.IsCompletedSuccessfully)),
                LinqExpression.Block(LinqExpression.Assign(result, payload), completed),
                LinqExpression.Block(
                    LinqExpression.Assign(result, LinqExpression.Convert(task, typeof(object))),
                    LinqExpression.Constant(false))));
    }
}
