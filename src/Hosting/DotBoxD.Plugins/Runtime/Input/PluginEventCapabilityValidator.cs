using System.Reflection;
using System.Runtime.CompilerServices;
using DotBoxD.Kernels.Model;

namespace DotBoxD.Plugins.Runtime.Input;

internal static class PluginEventCapabilityValidator
{
    private static readonly ConditionalWeakTable<Type, IReadOnlyDictionary<string, string>> CapabilityParameters = new();

    /// <summary>
    /// Requires the capability of every gated event property among <paramref name="parameters"/>, and of every
    /// gated member below an event property that the entrypoint's verified IR can read.
    /// </summary>
    public static void Validate<TEvent>(
        ExecutionPlan plan,
        KernelEntrypoints entrypoints,
        IReadOnlyList<Parameter> parameters)
    {
        var properties = RequiredCapabilities<TEvent>(parameters);
        var nested = PluginEventMemberCapabilities.GatedParameters(typeof(TEvent), parameters);
        ThrowIfMissing(plan, entrypoints, entrypoint => nested.Count == 0
            ? properties
            : properties.Union(PluginEventMemberReadCollector.Collect(plan, entrypoint, nested)));
    }

    /// <summary>
    /// Requires the capability of every gated member at any depth, for a kernel whose accepted events the host
    /// sends to the plugin whole, outside the verified IR.
    /// </summary>
    public static void ValidateWholeEvent<TEvent>(
        ExecutionPlan plan,
        KernelEntrypoints entrypoints,
        IReadOnlyList<Parameter> parameters)
    {
        var required = new HashSet<string>(RequiredCapabilities<TEvent>(parameters), StringComparer.Ordinal);
        foreach (var parameter in PluginEventMemberCapabilities.GatedParameters(typeof(TEvent), parameters).Values)
        {
            required.UnionWith(parameter.Capabilities);
        }

        ThrowIfMissing(plan, entrypoints, _ => required);
    }

    private static void ThrowIfMissing(
        ExecutionPlan plan,
        KernelEntrypoints entrypoints,
        Func<string, IEnumerable<string>> required)
    {
        var missing = new[] { entrypoints.ShouldHandle, entrypoints.Handle }
            .SelectMany(entrypoint => MissingCapabilities(plan, entrypoint, required(entrypoint)))
            .Order(StringComparer.Ordinal)
            .ToArray();
        if (missing.Length == 0)
        {
            return;
        }

        throw new SandboxValidationException([
            new SandboxDiagnostic(
                "DBXK044",
                "Plugin manifest requiredCapabilities do not match verified entrypoint capabilities " +
                $"(missing: {string.Join(", ", missing)}).")
        ]);
    }

    private static IReadOnlySet<string> RequiredCapabilities<TEvent>(IReadOnlyList<Parameter> parameters)
    {
        var parameterCapabilities = CapabilityParameters.GetValue(
            typeof(TEvent),
            static eventType => BuildCapabilityParameters(eventType));
        if (parameterCapabilities.Count == 0)
        {
            return EmptyCapabilities.Set;
        }

        var required = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < parameters.Count; i++)
        {
            if (parameterCapabilities.TryGetValue(parameters[i].Name, out var capability))
            {
                required.Add(capability);
            }
        }

        return required;
    }

    private static IEnumerable<string> MissingCapabilities(
        ExecutionPlan plan,
        string entrypoint,
        IEnumerable<string> required)
    {
        var declared = new HashSet<string>(
            plan.GetEntrypointMetadata(entrypoint).RequiredCapabilities,
            StringComparer.Ordinal);
        return required
            .Where(capability => !declared.Contains(capability))
            .Select(capability => $"{entrypoint}: {capability}");
    }

    private static IReadOnlyDictionary<string, string> BuildCapabilityParameters(Type eventType)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var property in ReadablePropertiesInHierarchy(eventType))
        {
            var capability = property.GetCustomAttribute<CapabilityAttribute>(inherit: false)?.Id;
            if (!string.IsNullOrWhiteSpace(capability))
            {
                var parameterName = PluginManifestNames.EventParameters.Prefix + property.Name;
                if (!result.ContainsKey(parameterName))
                {
                    result.Add(parameterName, capability);
                }
            }
        }

        return result;
    }

    internal static IEnumerable<PropertyInfo> ReadablePropertiesInHierarchy(Type eventType)
        => eventType.IsInterface ? InterfaceProperties(eventType) : ClassProperties(eventType);

    private static IEnumerable<PropertyInfo> ClassProperties(Type eventType)
    {
        for (var current = eventType; current is not null && current != typeof(object); current = current.BaseType)
        {
            foreach (var property in ReadableProperties(current))
            {
                yield return property;
            }
        }
    }

    // An interface has no base type; the properties it inherits are on its base interfaces. One that a more derived
    // interface redeclares is hidden, and its gate with it: the redeclared property is a different one.
    private static IEnumerable<PropertyInfo> InterfaceProperties(Type eventType)
    {
        var properties = eventType.GetInterfaces().Prepend(eventType).SelectMany(ReadableProperties).ToArray();
        return properties.Where(property => !properties.Any(other =>
            other.DeclaringType != property.DeclaringType &&
            string.Equals(other.Name, property.Name, StringComparison.Ordinal) &&
            property.DeclaringType!.IsAssignableFrom(other.DeclaringType)));
    }

    private static IEnumerable<PropertyInfo> ReadableProperties(Type declaring)
        => declaring
            .GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
            .Where(static property =>
                property.GetMethod?.IsPublic == true && property.GetIndexParameters().Length == 0);

    private static class EmptyCapabilities
    {
        public static readonly IReadOnlySet<string> Set = new HashSet<string>(StringComparer.Ordinal);
    }
}
