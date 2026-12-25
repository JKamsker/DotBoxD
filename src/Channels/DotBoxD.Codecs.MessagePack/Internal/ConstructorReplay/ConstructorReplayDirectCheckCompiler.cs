using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using MessagePack;

namespace DotBoxD.Codecs.MessagePack;

/// <summary>
/// Compiles a check that calls the constructor with copies of the current values and compares the result.
/// </summary>
internal static class ConstructorReplayDirectCheckCompiler
{
    public static Func<object, bool>? TryCreate(Type type, ConstructorReplayShape shape)
    {
        // Anything the check cannot see (callbacks, setters, computed keys, custom member formatters)
        // has to keep the formatter round trip.
        if (!RuntimeFeature.IsDynamicCodeCompiled ||
            !shape.BindsEveryMember ||
            typeof(IMessagePackSerializationCallbackReceiver).IsAssignableFrom(type) ||
            shape.ParameterProperties.Any(static property => Describe(property.PropertyType).Shape is null ||
                property.GetCustomAttribute<MessagePackFormatterAttribute>(true) is not null))
        {
            return null;
        }

        return ConstructorReplayValidatorCompiler.TryCreate(
            shape.Constructor!,
            shape.ParameterProperties,
            shape.ParameterProperties,
            static argument => Expression.Call(Bind("Copy", argument.Type), argument),
            static (propertyType, left, right) => Expression.Call(Bind("Equal", propertyType), left, right));
    }

    [RequiresUnreferencedCode("Only reached when the runtime compiles dynamic code.")]
    internal static MethodInfo Bind(string operation, Type type)
    {
        var (shape, element) = Describe(type);
        var values = shape == "Nullable" ? typeof(ConstructorReplayNullableValues<>) : typeof(ConstructorReplayValues<>);
        return values.MakeGenericType(element).GetMethod(operation + shape, BindingFlags.Public | BindingFlags.Static)!;
    }

    private static (string? Shape, Type Element) Describe(Type type)
    {
        if (ConstructorReplayValidatorCompiler.SupportsTypedEquality(type))
        {
            return ("Scalar", type);
        }

        if (type.IsArray)
        {
            var element = type.GetElementType()!;
            return type == element.MakeArrayType() ? DescribeElement("Array", element) : default;
        }

        if (!type.IsGenericType)
        {
            return default;
        }

        var definition = type.GetGenericTypeDefinition();
        var argument = type.GetGenericArguments()[0];
        return definition == typeof(Nullable<>) ? DescribeElement("Nullable", argument)
            : definition == typeof(List<>) ? DescribeElement("List", argument)
            : definition == typeof(IReadOnlyList<>) ? DescribeElement("ReadOnlyList", argument)
            : default;
    }

    // Immutable elements only: a shallow copy must be enough to protect the value being sent.
    private static (string? Shape, Type Element) DescribeElement(string shape, Type element) =>
        ConstructorReplayValidatorCompiler.SupportsTypedEquality(element) ? (shape, element) : default;
}
