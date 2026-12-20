using System.Reflection;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Plugins.Runtime.Rpc;
using LinqExpression = System.Linq.Expressions.Expression;

namespace DotBoxD.Hosting.Execution;

internal sealed partial class HostServiceCallTarget
{
    private static readonly object Unavailable = new();
    private readonly MethodInfo _method;
    private object? _typedInvoker;

    // Like CompletedInvoker, but reads the arguments straight from sandbox values instead of an object array.
    internal delegate bool TypedCompletedInvoker1(object? target, SandboxValue arg0, out object? result);

    internal delegate bool TypedCompletedInvoker2(object? target, SandboxValue arg0, SandboxValue arg1, out object? result);

    /// <summary>
    /// A completed-call invoker that takes the sandbox arguments directly, built on first use for one- and
    /// two-parameter methods whose parameters are plain scalars (string, int, long, double, bool). Each argument is
    /// converted exactly as <see cref="KernelRpcMarshaller.FromSandboxValue"/> would convert it, without the object
    /// array, the boxing, or the converter lookup. Null when the method has another shape.
    /// </summary>
    public Delegate? TypedInvoker
    {
        get
        {
            var invoker = Volatile.Read(ref _typedInvoker);
            if (invoker is null)
            {
                invoker = CreateTypedInvoker(_method) ?? Unavailable;
                Volatile.Write(ref _typedInvoker, invoker);
            }

            return invoker as Delegate;
        }
    }

    private static Delegate? CreateTypedInvoker(MethodInfo method)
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
            var body = CompletedBody(LinqExpression.Call(instance, method, callArguments), method.ReturnType, result);
            var delegateType = parameters.Length == 1 ? typeof(TypedCompletedInvoker1) : typeof(TypedCompletedInvoker2);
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
