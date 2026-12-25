using Microsoft.CodeAnalysis;

namespace DotBoxD.Plugins.Analyzer.Analysis.HookChains;

internal static class ExperimentalAttributeSource
{
    private const string ExperimentalAttributeName = "System.Diagnostics.CodeAnalysis.ExperimentalAttribute";
    private const string RequiresDynamicCodeAttributeName =
        "System.Diagnostics.CodeAnalysis.RequiresDynamicCodeAttribute";
    private const string RequiresUnreferencedCodeAttributeName =
        "System.Diagnostics.CodeAnalysis.RequiresUnreferencedCodeAttribute";
    private const string RequiresPreviewFeaturesAttributeName =
        "System.Runtime.Versioning.RequiresPreviewFeaturesAttribute";
    private static readonly HashSet<string> PlatformCompatibilityAttributeNames =
    [
        "System.Runtime.Versioning.SupportedOSPlatformAttribute",
        "System.Runtime.Versioning.UnsupportedOSPlatformAttribute",
        "System.Runtime.Versioning.ObsoletedOSPlatformAttribute",
    ];

    public static string FromTypes(params ITypeSymbol?[] types)
    {
        var diagnosticIds = new SortedSet<string>(StringComparer.Ordinal);
        var codeRequirementAttributes = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var previewFeatureAttributes = new SortedSet<string>(StringComparer.Ordinal);
        var platformAttributes = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var type in types)
        {
            CollectExperimental(type, diagnosticIds);
            Collect(
                type,
                codeRequirementAttributes,
                previewFeatureAttributes,
                platformAttributes,
                includeAvailabilityPlatforms: true);
        }

        return BuildSource(diagnosticIds, codeRequirementAttributes, previewFeatureAttributes, platformAttributes);
    }

    /// <summary>Returns the attributes that generated code needs to call a member with these types.</summary>
    /// <param name="called">
    /// The member that the generated code calls. The compiler reports experimental declaring and return types
    /// as well; platform and trimming requirements only apply to <paramref name="types"/>.
    /// </param>
    /// <param name="types">The types whose requirements the generated code takes over.</param>
    public static string FromCallWithSharedSupportedPlatform(IMethodSymbol called, params ITypeSymbol?[] types)
    {
        var diagnosticIds = new SortedSet<string>(StringComparer.Ordinal);
        AddExperimental(called, diagnosticIds);
        CollectExperimental(called.ContainingType, diagnosticIds);
        CollectExperimental(called.ReturnType, diagnosticIds);
        var codeRequirementAttributes = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var previewFeatureAttributes = new SortedSet<string>(StringComparer.Ordinal);
        var platformAttributes = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var type in types)
        {
            CollectExperimental(type, diagnosticIds);
            Collect(
                type,
                codeRequirementAttributes,
                previewFeatureAttributes,
                platformAttributes,
                includeAvailabilityPlatforms: false);
        }

        platformAttributes.UnionWith(SharedPlatformAttributeSource.FromTypes(types));
        return BuildSource(diagnosticIds, codeRequirementAttributes, previewFeatureAttributes, platformAttributes);
    }

    private static string BuildSource(
        SortedSet<string> diagnosticIds,
        SortedDictionary<string, string> codeRequirementAttributes,
        SortedSet<string> previewFeatureAttributes,
        SortedSet<string> platformAttributes)
    {
        var source = string.Empty;
        if (diagnosticIds.Count > 0)
        {
            source = "[global::System.Diagnostics.CodeAnalysis.ExperimentalAttribute(" +
                LiteralReader.StringLiteral(diagnosticIds.Min!) +
                ")]\n";
        }

        return source +
            string.Concat(codeRequirementAttributes.Values) +
            previewFeatureAttributes.Min +
            string.Concat(platformAttributes);
    }

    private static void CollectExperimental(ITypeSymbol? type, ISet<string> diagnosticIds)
    {
        if (type is IArrayTypeSymbol array)
        {
            CollectExperimental(array.ElementType, diagnosticIds);
        }

        for (var current = type as INamedTypeSymbol; current is not null; current = current.ContainingType)
        {
            AddExperimental(current, diagnosticIds);
            foreach (var argument in current.TypeArguments)
            {
                CollectExperimental(argument, diagnosticIds);
            }
        }
    }

    private static void AddExperimental(ISymbol symbol, ISet<string> diagnosticIds)
    {
        foreach (var attribute in symbol.GetAttributes())
        {
            if (attribute.AttributeClass?.ToDisplayString() == ExperimentalAttributeName &&
                attribute.ConstructorArguments.Length == 1 &&
                attribute.ConstructorArguments[0].Value is string diagnosticId)
            {
                diagnosticIds.Add(diagnosticId);
            }
        }
    }

    private static void Collect(
        ITypeSymbol? type,
        IDictionary<string, string> codeRequirementAttributes,
        ISet<string> previewFeatureAttributes,
        ISet<string> platformAttributes,
        bool includeAvailabilityPlatforms)
    {
        switch (type)
        {
            case null:
                return;
            case IArrayTypeSymbol array:
                Collect(
                    array.ElementType,
                    codeRequirementAttributes,
                    previewFeatureAttributes,
                    platformAttributes,
                    includeAvailabilityPlatforms);
                return;
            case INamedTypeSymbol named:
                CollectNamed(
                    named,
                    codeRequirementAttributes,
                    previewFeatureAttributes,
                    platformAttributes,
                    includeAvailabilityPlatforms);
                return;
        }
    }

    private static void CollectNamed(
        INamedTypeSymbol named,
        IDictionary<string, string> codeRequirementAttributes,
        ISet<string> previewFeatureAttributes,
        ISet<string> platformAttributes,
        bool includeAvailabilityPlatforms)
    {
        foreach (var attribute in named.GetAttributes())
        {
            CollectCodeRequirementAttribute(attribute, codeRequirementAttributes);
            CollectPreviewFeatureAttribute(attribute, previewFeatureAttributes);
            if (PlatformCompatibilityAttributeSource(attribute) is { } source &&
                (includeAvailabilityPlatforms || !SharedPlatformAttributeSource.IsAvailabilityAttribute(attribute)))
            {
                platformAttributes.Add(source);
            }
        }

        foreach (var argument in named.TypeArguments)
        {
            Collect(
                argument,
                codeRequirementAttributes,
                previewFeatureAttributes,
                platformAttributes,
                includeAvailabilityPlatforms);
        }
    }

    private static void CollectPreviewFeatureAttribute(AttributeData attribute, ISet<string> attributes)
    {
        if (attribute.AttributeClass is not { } attributeClass ||
            attributeClass.ToDisplayString() != RequiresPreviewFeaturesAttributeName ||
            !FrameworkCollectionIdentity.IsFrameworkType(attributeClass))
        {
            return;
        }

        if (attribute.ConstructorArguments.Length > 1 ||
            attribute.ConstructorArguments.Any(argument => argument.Value is not (null or string)))
        { return; }
        var arguments = attribute.ConstructorArguments
            .Select(argument => LiteralReader.ObjectLiteral(argument.Value)).ToList();
        arguments.AddRange(attribute.NamedArguments.Where(argument => argument.Key == "Url")
            .Select(argument => "Url = " + LiteralReader.ObjectLiteral(argument.Value.Value)));
        attributes.Add("[global::System.Runtime.Versioning.RequiresPreviewFeaturesAttribute" +
            (arguments.Count == 0 ? "" : "(" + string.Join(", ", arguments) + ")") + "]\n");
    }

    private static void CollectCodeRequirementAttribute(
        AttributeData attribute,
        IDictionary<string, string> codeRequirementAttributes)
    {
        var attributeClass = attribute.AttributeClass;
        var name = attributeClass?.ToDisplayString();
        if (name is not RequiresDynamicCodeAttributeName and not RequiresUnreferencedCodeAttributeName ||
            attribute.ConstructorArguments.Length != 1 ||
            attribute.ConstructorArguments[0].Value is not string message)
        {
            return;
        }

        var url = attribute.NamedArguments.FirstOrDefault(pair => pair.Key == "Url").Value.Value as string;
        var urlAssignment = url is null
            ? string.Empty
            : ", Url = " + LiteralReader.StringLiteral(url);
        if (!codeRequirementAttributes.ContainsKey(attributeClass!.Name))
        {
            codeRequirementAttributes.Add(
                attributeClass.Name,
                "[global::System.Diagnostics.CodeAnalysis." + attributeClass.Name + "(" +
                LiteralReader.StringLiteral(message) + urlAssignment + ")]\n");
        }
    }

    private static string? PlatformCompatibilityAttributeSource(AttributeData attribute)
    {
        var attributeType = attribute.AttributeClass;
        if (attributeType is null ||
            !PlatformCompatibilityAttributeNames.Contains(attributeType.ToDisplayString()) ||
            attribute.ConstructorArguments.Length == 0 ||
            attribute.ConstructorArguments.Any(argument => argument.Value is not string))
        {
            return null;
        }

        var arguments = string.Join(
            ", ",
            attribute.ConstructorArguments.Select(argument => LiteralReader.StringLiteral((string)argument.Value!)));
        arguments += string.Concat(attribute.NamedArguments
            .Where(static argument => argument.Key == "Url")
            .Select(static argument => ", Url = " + LiteralReader.ObjectLiteral(argument.Value.Value)));
        return "[" + attributeType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) +
            "(" + arguments + ")]\n";
    }

}
