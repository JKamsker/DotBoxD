using Microsoft.CodeAnalysis;

namespace DotBoxD.Plugins.Analyzer.Analysis.UI;

internal static class UiHandlerAttributeResolver
{
    private const string AuthoringAssemblyName = "DotBoxD.UI";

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
