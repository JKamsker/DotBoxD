using System.Reflection;
using System.Runtime.CompilerServices;
using LinqExpression = System.Linq.Expressions.Expression;

namespace DotBoxD.Hosting.Execution;

internal sealed class HostServiceCallTarget
{
    private static readonly ConditionalWeakTable<Type, Func<object?, CancellationToken, ValueTask<object?>>> ReturnReaders = new();
    private static readonly object NoTypedInvoker = new();
    private static readonly MethodInfo ReadGenericTaskMethod =
        typeof(HostServiceCallTarget).GetMethod(nameof(ReadGenericTaskAsync), BindingFlags.Static | BindingFlags.NonPublic)!;
    private static readonly MethodInfo ReadGenericValueTaskMethod =
        typeof(HostServiceCallTarget).GetMethod(nameof(ReadGenericValueTaskAsync), BindingFlags.Static | BindingFlags.NonPublic)!;

    private readonly Func<object?, object?[], object?> _invoke;
    private readonly Func<object?, CancellationToken, ValueTask<object?>> _readReturn;
    private readonly HostServiceCompletedInvoker? _invokeCompleted;
    private readonly MethodInfo _method;
    private object? _typedInvoker;

    public HostServiceCallTarget(MethodInfo method)
    {
        _method = method;
        ReturnType = method.ReturnType;
        ParameterTypes = method.GetParameters()
            .Select(static parameter => parameter.ParameterType)
            .ToArray();
        _invoke = CreateInvoker(method);
        _readReturn = ReturnReaders.GetValue(method.ReturnType, CreateReturnReader);
        _invokeCompleted = HostServiceCompletedInvokerFactory.Create(method);
    }

    public Type ReturnType { get; }

    public Type[] ParameterTypes { get; }

    /// <summary>
    /// A <see cref="HostServiceTypedInvoker1"/> or <see cref="HostServiceTypedInvoker2"/> that takes the sandbox
    /// arguments directly, built on first use. Null when the method's parameters are not one or two plain scalars.
    /// </summary>
    public Delegate? TypedInvoker
    {
        get
        {
            var invoker = Volatile.Read(ref _typedInvoker);
            if (invoker is null)
            {
                invoker = HostServiceTypedInvokerFactory.Create(_method) ?? NoTypedInvoker;
                Volatile.Write(ref _typedInvoker, invoker);
            }

            return invoker as Delegate;
        }
    }

    public object? Invoke(object? target, object?[] arguments)
        => _invoke(target, arguments);

    /// <summary>
    /// Invokes the method; returns <see langword="true"/> and the payload when it already completed successfully,
    /// otherwise <see langword="false"/> and the raw return value for <see cref="ReadReturnAsync"/>.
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

    public ValueTask<object?> ReadReturnAsync(object? result, CancellationToken cancellationToken)
        => _readReturn(result, cancellationToken);

    public static bool IsTaskLike(Type type)
        => type == typeof(Task) ||
           type == typeof(ValueTask) ||
           IsGenericTask(type) ||
           IsGenericValueTask(type);

    public static Type? UnwrapReturnType(Type type)
    {
        if (type == typeof(void) || type == typeof(Task) || type == typeof(ValueTask))
        {
            return null;
        }

        if ((IsGenericTask(type) || IsGenericValueTask(type)) && type.GetGenericArguments() is [var payload])
        {
            return payload;
        }

        return type;
    }

    private static Func<object?, object?[], object?> CreateInvoker(MethodInfo method)
    {
        try
        {
            var target = LinqExpression.Parameter(typeof(object), "target");
            var arguments = LinqExpression.Parameter(typeof(object?[]), "arguments");
            var parameters = method.GetParameters();
            var callArguments = new LinqExpression[parameters.Length];
            for (var i = 0; i < parameters.Length; i++)
            {
                var value = LinqExpression.ArrayIndex(arguments, LinqExpression.Constant(i));
                callArguments[i] = LinqExpression.Convert(value, parameters[i].ParameterType);
            }

            var instance = method.IsStatic
                ? null
                : LinqExpression.Convert(target, method.DeclaringType!);
            var call = LinqExpression.Call(instance, method, callArguments);
            LinqExpression body = method.ReturnType == typeof(void)
                ? LinqExpression.Block(call, LinqExpression.Constant(null, typeof(object)))
                : LinqExpression.Convert(call, typeof(object));
            return LinqExpression.Lambda<Func<object?, object?[], object?>>(body, target, arguments).Compile();
        }
        catch (ArgumentException)
        {
            return method.Invoke;
        }
        catch (InvalidOperationException)
        {
            return method.Invoke;
        }
    }

    private static Func<object?, CancellationToken, ValueTask<object?>> CreateReturnReader(Type returnType)
    {
        if (returnType == typeof(void))
        {
            return static (_, _) => ValueTask.FromResult<object?>(null);
        }

        if (returnType == typeof(ValueTask))
        {
            return ReadValueTaskAsync;
        }

        if (returnType == typeof(Task))
        {
            return ReadTaskAsync;
        }

        if (IsGenericValueTask(returnType))
        {
            return (Func<object?, CancellationToken, ValueTask<object?>>)ReadGenericValueTaskMethod
                .MakeGenericMethod(returnType.GetGenericArguments()[0])
                .CreateDelegate(typeof(Func<object?, CancellationToken, ValueTask<object?>>));
        }

        if (IsGenericTask(returnType))
        {
            return (Func<object?, CancellationToken, ValueTask<object?>>)ReadGenericTaskMethod
                .MakeGenericMethod(returnType.GetGenericArguments()[0])
                .CreateDelegate(typeof(Func<object?, CancellationToken, ValueTask<object?>>));
        }

        return static (result, _) => ValueTask.FromResult(result);
    }

    private static async ValueTask<object?> ReadValueTaskAsync(object? result, CancellationToken cancellationToken)
    {
        var valueTask = (ValueTask)result!;
        if (valueTask.IsCompleted)
        {
            await valueTask.ConfigureAwait(false);
            return null;
        }

        await valueTask.AsTask().WaitAsync(cancellationToken).ConfigureAwait(false);
        return null;
    }

    private static async ValueTask<object?> ReadTaskAsync(object? result, CancellationToken cancellationToken)
    {
        var task = (Task)result!;
        if (task.IsCompleted)
        {
            await task.ConfigureAwait(false);
            return null;
        }

        await task.WaitAsync(cancellationToken).ConfigureAwait(false);
        return null;
    }

    private static async ValueTask<object?> ReadGenericValueTaskAsync<T>(
        object? result,
        CancellationToken cancellationToken)
    {
        var valueTask = (ValueTask<T>)result!;
        if (valueTask.IsCompleted)
        {
            return await valueTask.ConfigureAwait(false);
        }

        return await valueTask.AsTask().WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async ValueTask<object?> ReadGenericTaskAsync<T>(object? result, CancellationToken cancellationToken)
    {
        var task = (Task<T>)result!;
        return task.IsCompleted
            ? await task.ConfigureAwait(false)
            : await task.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    private static bool IsGenericTask(Type type)
        => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Task<>);

    private static bool IsGenericValueTask(Type type)
        => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(ValueTask<>);
}
