using Microsoft.CodeAnalysis;

namespace DotBoxD.Plugins.Analyzer.Analysis.UI;

internal static class UiHandlerAttributeResolver
{
    public const string LocalMetadataName = "DotBoxD.UI.Authoring.UiLocalHandlerAttribute";
    public const string RemoteMetadataName = "DotBoxD.UI.Authoring.UiRemoteHandlerAttribute";
    private const string AuthoringAssemblyName = "DotBoxD.UI";

    /// <summary>Returns the genuine local or remote handler marker, ignoring same-named foreign types.</summary>
    public static AttributeData? Find(IEnumerable<AttributeData> attributes, Compilation compilation, bool remote)
        => Get(compilation, remote ? RemoteMetadataName : LocalMetadataName) is { } expected
            ? attributes.FirstOrDefault(attribute => SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, expected))
            : null;

    public static INamedTypeSymbol? Get(Compilation compilation, string metadataName)
    {
        foreach (var reference in compilation.References)
        {
            if (compilation.GetAssemblyOrModuleSymbol(reference) is IAssemblySymbol { Identity.Name: AuthoringAssemblyName } authoring)
            { return authoring.GetTypeByMetadataName(metadataName); }
        }

        return null;
    }
}
