using System.Linq.Expressions;
using System.Reflection;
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
        if (!shape.BindsEveryMember ||
            typeof(IMessagePackSerializationCallbackReceiver).IsAssignableFrom(type) ||
            !shape.ParameterProperties.All(static property =>
                !property.IsDefined(typeof(MessagePackFormatterAttribute), true) &&
                GetCopier(property.PropertyType) is not null))
        {
            return null;
        }

        return ConstructorReplayValidatorCompiler.TryCreate(
            shape.Constructor!,
            shape.ParameterProperties,
            shape.ParameterProperties,
            static argument => Expression.Call(GetCopier(argument.Type)!, argument),
            static (propertyType, left, right) =>
                Expression.Call(GetComparer(propertyType), left, right));
    }

    private static MethodInfo? GetCopier(Type type)
    {
        var (shape, element) = Describe(type);
        return shape is null
            ? null
            : Bind("Copy" + shape, element);
    }

    private static MethodInfo GetComparer(Type type)
    {
        var (shape, element) = Describe(type);
        return Bind("Equal" + shape, element);
    }

    private static MethodInfo Bind(string name, Type element) =>
        typeof(ConstructorReplayValues).GetMethod(name, BindingFlags.Public | BindingFlags.Static)!
            .MakeGenericMethod(element);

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
