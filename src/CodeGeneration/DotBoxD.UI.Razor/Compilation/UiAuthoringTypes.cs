using Microsoft.CodeAnalysis;

namespace DotBoxD.UI.Razor;

/// <summary>
/// Resolves authoring contracts from the DotBoxD.UI reference, so a same-named type in another
/// assembly neither matches nor makes the lookup ambiguous.
/// </summary>
internal static class UiAuthoringTypes
{
    public const string Component = Namespace + "UiRazorComponentAttribute";
    public const string LocalHandler = Namespace + "UiLocalHandlerAttribute";
    public const string RemoteHandler = Namespace + "UiRemoteHandlerAttribute";
    public const string ComponentInterface = Namespace + "IUiComponent";
    public const string Builder = Namespace + "UiBuilder";
    public const string Element = Namespace + "UiElement";
    public const string KernelDefinition = Namespace + "UiKernelDefinition`2";
    private const string Namespace = "DotBoxD.UI.Authoring.";
    private const string AssemblyName = "DotBoxD.UI";

    public static AttributeData? Find(IEnumerable<AttributeData> attributes, Compilation compilation, string metadataName)
        => Get(compilation, metadataName) is { } expected
            ? attributes.FirstOrDefault(attribute => SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, expected))
            : null;

    public static INamedTypeSymbol? Get(Compilation compilation, string metadataName)
    {
        foreach (var reference in compilation.References)
        {
            if (compilation.GetAssemblyOrModuleSymbol(reference) is IAssemblySymbol { Identity.Name: AssemblyName } authoring)
            { return authoring.GetTypeByMetadataName(metadataName); }
        }

        return null;
    }
}
