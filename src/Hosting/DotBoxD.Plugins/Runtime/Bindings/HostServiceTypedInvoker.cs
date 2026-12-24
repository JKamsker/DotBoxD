using System.Reflection;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Plugins.Runtime.Rpc;
using LinqExpression = System.Linq.Expressions.Expression;

namespace DotBoxD.Hosting.Execution;

/// <summary>
/// Like <see cref="HostServiceCompletedInvoker"/>, but reads the argument straight from its sandbox value instead of
/// an object array.
/// </summary>
internal delegate bool HostServiceTypedInvoker1(object? target, SandboxValue arg0, out object? result);

/// <inheritdoc cref="HostServiceTypedInvoker1"/>
internal delegate bool HostServiceTypedInvoker2(object? target, SandboxValue arg0, SandboxValue arg1, out object? result);

/// <summary>
/// Builds completed-call invokers for one- and two-parameter methods whose parameters are plain scalars (string, int,
/// long, double, bool). Each argument is converted exactly as <see cref="KernelRpcMarshaller.FromSandboxValue"/> would
/// convert it, without the object array, the boxing, or the converter lookup.
/// </summary>
internal static class HostServiceTypedInvokerFactory
{
    /// <summary>Returns the invoker, or null when the method has another shape.</summary>
    public static Delegate? Create(MethodInfo method)
    {
        var parameters = method.GetParameters();
        if (parameters.Length is < 1 or > 2 ||
            parameters.Any(static parameter => HostServiceTypedArguments.ReaderFor(parameter.ParameterType) is null))
        {
            return null;
        }

        try
        {
            var target = LinqExpression.Parameter(typeof(object), "target");
            var arguments = parameters
                .Select(static (_, index) => LinqExpression.Parameter(typeof(SandboxValue), $"arg{index}"))
                .ToArray();
            var result = LinqExpression.Parameter(typeof(object).MakeByRefType(), "result");
            var callArguments = parameters
                .Select((parameter, index) => (LinqExpression)LinqExpression.Call(
                    HostServiceTypedArguments.ReaderFor(parameter.ParameterType)!,
                    arguments[index]))
                .ToArray();
            var instance = method.IsStatic ? null : LinqExpression.Convert(target, method.DeclaringType!);
            var call = LinqExpression.Call(instance, method, callArguments);
            var body = HostServiceCompletedInvokerFactory.CompletedBody(call, method.ReturnType, result);
            var delegateType = parameters.Length == 1 ? typeof(HostServiceTypedInvoker1) : typeof(HostServiceTypedInvoker2);
            return LinqExpression.Lambda(delegateType, body, [target, .. arguments, result]).Compile();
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
}
