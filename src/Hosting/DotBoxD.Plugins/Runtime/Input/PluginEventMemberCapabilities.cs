using System.Reflection;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Plugins.Runtime.Rpc;

namespace DotBoxD.Plugins.Runtime.Input;

/// <summary>An event parameter whose CLR type has a gated member somewhere below it.</summary>
/// <param name="Type">The CLR type of the event property.</param>
/// <param name="HasMemberIndexes">
/// False when a custom adapter gives the parameter a different shape than the CLR type marshals to, so a
/// <c>record.get</c> index cannot be traced to a member.
/// </param>
/// <param name="Capabilities">The capability of every gated member below the property.</param>
internal readonly record struct GatedEventParameter(
    Type Type,
    bool HasMemberIndexes,
    IReadOnlySet<string> Capabilities);

/// <summary>Finds <c>[Capability]</c> on the members of the DTOs, lists and maps an event property carries.</summary>
internal static class PluginEventMemberCapabilities
{
    public static IReadOnlyDictionary<string, GatedEventParameter> GatedParameters(
        Type eventType,
        IReadOnlyList<Parameter> parameters)
    {
        var gated = new Dictionary<string, GatedEventParameter>(StringComparer.Ordinal);
        foreach (var property in PluginEventCapabilityValidator.ReadablePropertiesInHierarchy(eventType))
        {
            var name = PluginManifestNames.EventParameters.Prefix + property.Name;

            // A parameter without a record (a scalar, or the key of a polymorphic handle) carries no member.
            if (gated.ContainsKey(name) ||
                parameters.FirstOrDefault(candidate => string.Equals(candidate.Name, name, StringComparison.Ordinal))
                    is not { } parameter ||
                !ContainsRecord(parameter.Type))
            {
                continue;
            }

            var capabilities = new HashSet<string>(StringComparer.Ordinal);
            UnmarshalledMemberCapabilities.AddAll(property.PropertyType, capabilities);
            if (capabilities.Count == 0)
            {
                // Most events have no gate, and a custom adapter's type may be one the marshaller cannot handle.
                continue;
            }

            var hasMemberIndexes = MarshalsAs(property.PropertyType, parameter.Type);
            if (hasMemberIndexes)
            {
                capabilities.Clear();
                AddAll(property.PropertyType, capabilities);
            }

            if (capabilities.Count > 0)
            {
                gated.Add(name, new GatedEventParameter(property.PropertyType, hasMemberIndexes, capabilities));
            }
        }

        return gated;
    }

    /// <summary>
    /// Adds the capability of every gated member reachable from a value of <paramref name="type"/>, which must be
    /// a type the marshaller supports.
    /// </summary>
    public static void AddAll(Type type, ISet<string> capabilities)
        => AddAll(type, capabilities, []);

    /// <summary>
    /// Adds the capability that gates <paramref name="member"/>, if there is one. With <paramref name="inherit"/>
    /// that includes the gate of a property it overrides.
    /// </summary>
    public static void AddMember(MemberInfo member, ISet<string> capabilities, bool inherit = true)
    {
        var attribute = inherit
            ? member.GetCustomAttribute<CapabilityAttribute>(inherit: true)
            : member.GetCustomAttributes(typeof(CapabilityAttribute), inherit: false).FirstOrDefault() as CapabilityAttribute;
        if (attribute?.Id is { } capability &&
            !string.IsNullOrWhiteSpace(capability))
        {
            capabilities.Add(capability);
        }
    }

    private static void AddAll(Type type, ISet<string> capabilities, HashSet<Type> visited)
    {
        if (!visited.Add(type))
        {
            return;
        }

        if (KernelRpcMarshaller.ElementType(type) is { } element)
        {
            AddAll(element, capabilities, visited);
            return;
        }

        if (KernelRpcMarshaller.MapTypes(type) is { } map)
        {
            // Map keys are always scalars.
            AddAll(map.Value, capabilities, visited);
            return;
        }

        foreach (var member in KernelRpcMarshaller.RecordMembers(type))
        {
            AddMember(member, capabilities);
            AddAll(KernelRpcMarshaller.RecordMemberType(member), capabilities, visited);
        }
    }

    private static bool ContainsRecord(SandboxType type)
        => string.Equals(type.Name, "Record", StringComparison.Ordinal) || type.Arguments.Any(ContainsRecord);

    private static bool MarshalsAs(Type type, SandboxType parameterType)
    {
        try
        {
            return KernelRpcMarshaller.SandboxTypeOf(type) == parameterType;
        }
        catch (Exception exception) when (exception is
            NotSupportedException or InvalidOperationException or InvalidProgramException or ArgumentException ||
            UnmarshalledMemberCapabilities.IsLoadFailure(exception))
        {
            // The marshaller compiles a getter per member, which fails in several ways for a type that only a custom
            // adapter can project (a ref return, a pointer, a span, a type in an assembly that is not deployed).
            return false;
        }
    }
}
