using System.Reflection;

namespace DotBoxD.Plugins.Runtime.Input;

/// <summary>
/// Finds gated members below a CLR type that only a custom event adapter can project. The marshaller's shape rules
/// do not apply to such a type (it may be an interface, an unusual collection, or hide members), so this looks at
/// every public member and never rejects a type.
/// </summary>
internal static class UnmarshalledMemberCapabilities
{
    private const BindingFlags DeclaredPublicInstance =
        BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly;

    public static void AddAll(Type type, ISet<string> capabilities)
        => AddAll(type, capabilities, []);

    private static void AddAll(Type type, ISet<string> capabilities, HashSet<Type> visited)
    {
        if (type.GetElementType() is { } element)
        {
            AddAll(element, capabilities, visited);
            return;
        }

        foreach (var argument in type.GetGenericArguments())
        {
            AddAll(argument, capabilities, visited);
        }

        // Members of a generic type are looked at once per definition, and its arguments separately above. That
        // keeps the walk finite for a type that nests ever larger versions of itself.
        if (type.IsGenericParameter ||
            IsFrameworkType(type) ||
            !visited.Add(type.IsGenericType ? type.GetGenericTypeDefinition() : type))
        {
            return;
        }

        for (var current = type; current is not null && !IsFrameworkType(current); current = current.BaseType)
        {
            AddMembers(current, capabilities, visited);
        }

        // An interface can declare the gated member, or name the element type of a custom collection.
        foreach (var contract in type.GetInterfaces())
        {
            AddAll(contract, capabilities, visited);
        }
    }

    private static void AddMembers(Type declaring, ISet<string> capabilities, HashSet<Type> visited)
    {
        foreach (var property in declaring.GetProperties(DeclaredPublicInstance))
        {
            if (property.GetMethod?.IsPublic == true)
            {
                PluginEventMemberCapabilities.AddMember(property, capabilities);
                AddAll(property.PropertyType, capabilities, visited);
            }
        }

        foreach (var field in declaring.GetFields(DeclaredPublicInstance))
        {
            AddAll(field.FieldType, capabilities, visited);
        }
    }

    private static bool IsFrameworkType(Type type)
        => type.Namespace is { } name &&
           (string.Equals(name, "System", StringComparison.Ordinal) ||
            name.StartsWith("System.", StringComparison.Ordinal));
}
