using System.Reflection;
using DotBoxD.Plugins.Runtime.Rpc;

namespace DotBoxD.Plugins.Runtime.Input;

/// <summary>
/// Finds gated members below a CLR type that only a custom event adapter can project. The marshaller's shape rules
/// do not apply to such a type (it may be an interface, an unusual collection, or hide members), so this looks at
/// every public member and never rejects a type, also when a member's type is in an assembly that is not deployed.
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

        AddMembers(type, capabilities, visited);
        if (type.BaseType is { } baseType)
        {
            AddAll(baseType, capabilities, visited);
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
                // Base types are walked too, so an inherited gate is found where it is declared. Looking it up from
                // here would load the types in the property's signature.
                PluginEventMemberCapabilities.AddMember(property, capabilities, inherit: false);
                AddMemberType(property, capabilities, visited);
            }
        }

        foreach (var field in declaring.GetFields(DeclaredPublicInstance))
        {
            AddMemberType(field, capabilities, visited);
        }
    }

    private static void AddMemberType(MemberInfo member, ISet<string> capabilities, HashSet<Type> visited)
    {
        Type type;
        try
        {
            type = KernelRpcMarshaller.RecordMemberType(member);
        }
        catch (Exception exception) when (IsLoadFailure(exception))
        {
            // No value of a type that cannot load can exist, so there is nothing gated to read below this member.
            return;
        }

        AddAll(type, capabilities, visited);
    }

    public static bool IsLoadFailure(Exception exception)
        => exception is FileNotFoundException or FileLoadException or BadImageFormatException or TypeLoadException;

    private static bool IsFrameworkType(Type type)
        => type.Assembly.GetName().Name is { } name &&
           (string.Equals(name, "System", StringComparison.Ordinal) ||
            name.StartsWith("System.", StringComparison.Ordinal));
}
