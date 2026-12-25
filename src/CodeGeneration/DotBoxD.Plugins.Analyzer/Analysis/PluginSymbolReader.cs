using DotBoxD.Plugins.Analyzer.Analysis.Lowering;
using DotBoxD.Plugins.Analyzer.Analysis.Rpc;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace DotBoxD.Plugins.Analyzer.Analysis;

internal static class PluginSymbolReader
{
    public static string? PluginId(IReadOnlyList<AttributeData> attributes, Compilation compilation)
    {
        var pluginAttribute = compilation.GetTypeByMetadataName(DotBoxDMetadataNames.PluginAttribute);
        if (pluginAttribute is null)
        {
            return null;
        }

        for (var i = 0; i < attributes.Count; i++)
        {
            var attribute = attributes[i];
            if (SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, pluginAttribute))
            {
                return attribute.ConstructorArguments.Length > 0
                    ? attribute.ConstructorArguments[0].Value as string
                    : null;
            }
        }

        return null;
    }

    public static IReadOnlyList<INamedTypeSymbol> EventTypes(INamedTypeSymbol kernelType)
    {
        var eventTypes = new List<INamedTypeSymbol>();
        foreach (var implementedInterface in kernelType.AllInterfaces)
        {
            if (IsEventKernelInterface(implementedInterface) &&
                implementedInterface.TypeArguments.Length > 0 &&
                implementedInterface.TypeArguments[0] is INamedTypeSymbol eventType)
            {
                eventTypes.Add(eventType);
            }
        }

        return eventTypes;
    }

    private static bool IsEventKernelInterface(INamedTypeSymbol type)
        => PluginAnalyzer.IsEventKernelInterface(type);

    public static EquatableArray<EventPropertyModel> EventProperties(
        INamedTypeSymbol eventType,
        Compilation compilation)
    {
        var properties = PluginEventPropertyReader.Read(eventType);
        if (properties.Length == 0)
        {
            return default;
        }

        var models = new EventPropertyModel[properties.Length];
        for (var i = 0; i < properties.Length; i++)
        {
            var property = properties[i];
            RejectNullableReferenceEventProperty(eventType, property);
            if (PolymorphicHandleMetadataReader.TryResolve(property.Type, compilation, out var handle))
            {
                models[i] = new EventPropertyModel(
                    property.Name,
                    handle.KeyManifestTag,
                    handle.KeySandboxTypeSource,
                    Capability(property, compilation));
                continue;
            }

            // The full marshaller-eligible set (scalars + Guid + enum + list/array + Dictionary + DTO record) is
            // classified here, not just the 5 scalars: a non-scalar property becomes a real tag plus the C#
            // SandboxType the kernel parameter declares, so a thin event carrying a Guid id (or richer payload)
            // is no longer rejected wholesale. Genuinely unmarshallable types stay 'unsupported' and fail safe.
            var source = SandboxTypeSourceEmitter.TryEmit(property.Type);
            models[i] = new EventPropertyModel(
                property.Name,
                SandboxTypeSourceEmitter.ManifestTag(property.Type),
                source ?? string.Empty,
                Capability(property, compilation));
        }

        return EquatableArray<EventPropertyModel>.FromOwned(models);
    }

    private static void RejectNullableReferenceEventProperty(
        INamedTypeSymbol eventType,
        IPropertySymbol property)
    {
        if ((property.NullableAnnotation == NullableAnnotation.Annotated ||
             property.Type.NullableAnnotation == NullableAnnotation.Annotated) &&
            property.Type.IsReferenceType)
        {
            throw new NotSupportedException(
                $"Event property '{eventType.ToDisplayString()}.{property.Name}' is a nullable reference type; " +
                "plugin event parameters cannot encode null reference values.");
        }
    }

    // An override keeps the gate of the property it overrides unless it declares its own.
    public static string? Capability(IPropertySymbol property, Compilation compilation)
        => DeclaredCapability(property, compilation) ??
           (property.OverriddenProperty is { } overridden ? Capability(overridden, compilation) : null);

    private static string? DeclaredCapability(IPropertySymbol property, Compilation compilation)
    {
        foreach (var attribute in property.GetAttributes())
        {
            if (!IsDotBoxDAttribute(attribute, compilation, DotBoxDMetadataNames.CapabilityAttribute))
            {
                continue;
            }

            if (attribute.ConstructorArguments.Length != 1 ||
                attribute.ConstructorArguments[0].Value is not string id ||
                string.IsNullOrWhiteSpace(id))
            {
                throw new NotSupportedException(
                    $"Capability on event property '{property.Name}' must not be empty or whitespace.");
            }

            if (ContainsControlCharacter(id))
            {
                throw new NotSupportedException(
                    $"Capability on event property '{property.Name}' has invalid capability id; " +
                    "capability id must not contain control characters.");
            }

            return id;
        }

        return null;
    }

    private static bool IsDotBoxDAttribute(AttributeData attribute, Compilation compilation, string metadataName)
        => compilation.GetTypeByMetadataName(metadataName) is { } expected &&
           SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, expected);

    private static bool ContainsControlCharacter(string value)
    {
        for (var i = 0; i < value.Length; i++)
        {
            if (char.IsControl(value[i]))
            {
                return true;
            }
        }

        return false;
    }

    public static EquatableArray<LiveSettingModel> LiveSettings(
        INamedTypeSymbol kernelType,
        SemanticModel semanticModel,
        CancellationToken cancellationToken)
    {
        var liveSettingAttribute = semanticModel.Compilation.GetTypeByMetadataName(
            DotBoxDMetadataNames.LiveSettingAttribute);
        if (liveSettingAttribute is null)
        {
            return default;
        }

        var count = CountLiveSettingProperties(kernelType, liveSettingAttribute);
        if (count == 0)
        {
            return default;
        }

        var names = new HashSet<string>(StringComparer.Ordinal);
        var settings = new LiveSettingModel[count];
        var index = 0;
        foreach (var property in LiveSettingProperties(kernelType, liveSettingAttribute))
        {
            if (!names.Add(property.Name))
            {
                throw new NotSupportedException($"Live setting '{property.Name}' is declared more than once.");
            }

            settings[index] = ToLiveSetting(property, semanticModel, cancellationToken);
            index++;
        }

        return EquatableArray<LiveSettingModel>.FromOwned(settings);
    }

    private static IEnumerable<IPropertySymbol> LiveSettingProperties(
        INamedTypeSymbol kernelType,
        INamedTypeSymbol liveSettingAttribute)
    {
        for (var current = kernelType; current is not null; current = current.BaseType)
        {
            foreach (var member in current.GetMembers())
            {
                if (member is IPropertySymbol property && IsLiveSetting(property, liveSettingAttribute))
                {
                    ValidateLiveSettingProperty(property);
                    yield return property;
                }
            }
        }
    }

    private static int CountLiveSettingProperties(
        INamedTypeSymbol kernelType,
        INamedTypeSymbol liveSettingAttribute)
    {
        var count = 0;
        foreach (var property in LiveSettingProperties(kernelType, liveSettingAttribute))
        {
            _ = property;
            count++;
        }

        return count;
    }

    private static bool IsLiveSetting(IPropertySymbol property, INamedTypeSymbol liveSettingAttribute)
    {
        foreach (var attribute in property.GetAttributes())
        {
            if (SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, liveSettingAttribute))
            {
                return true;
            }
        }

        return false;
    }

    private static void ValidateLiveSettingProperty(IPropertySymbol property)
    {
        if (property.DeclaredAccessibility != Accessibility.Public ||
            property.IsStatic ||
            property.Parameters.Length != 0 ||
            property.GetMethod is null ||
            property.SetMethod is null ||
            property.GetMethod.DeclaredAccessibility != Accessibility.Public ||
            property.SetMethod.DeclaredAccessibility != Accessibility.Public ||
            property.SetMethod.IsInitOnly)
        {
            throw new NotSupportedException(
                $"Live setting '{property.Name}' must be a public instance property with public get and set accessors.");
        }
    }

    private static LiveSettingModel ToLiveSetting(
        IPropertySymbol property,
        SemanticModel semanticModel,
        CancellationToken cancellationToken)
    {
        var syntax = DeclaringPropertySyntax(property, cancellationToken);
        var type = DotBoxDTypeNameReader.LiveSettingTypeName(property.Type);
        var defaultValue = LiteralReader.DefaultObjectValue(
            property.Type,
            syntax?.Initializer?.Value,
            semanticModel,
            cancellationToken);
        var range = PluginLiveSettingRangeReader.Read(property, type, defaultValue);
        return new LiveSettingModel(
            property.Name,
            type,
            LiveSettingSymbolKey(property),
            LiteralReader.ObjectLiteral(defaultValue),
            range.Min,
            range.Max);
    }

    private static string LiveSettingSymbolKey(IPropertySymbol property)
        => property.ContainingType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) +
            "." + property.MetadataName;

    private static PropertyDeclarationSyntax? DeclaringPropertySyntax(
        IPropertySymbol property,
        CancellationToken cancellationToken)
    {
        foreach (var reference in property.DeclaringSyntaxReferences)
        {
            if (reference.GetSyntax(cancellationToken) is PropertyDeclarationSyntax syntax)
            {
                return syntax;
            }
        }

        return null;
    }

}
