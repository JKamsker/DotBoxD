using Microsoft.CodeAnalysis;

namespace DotBoxD.UI.Razor;

internal static class UiRazorStateTypes
{
    public static ITypeSymbol Resolve(Compilation compilation, string type) => type switch
    {
        "int" => compilation.GetSpecialType(SpecialType.System_Int32),
        "bool" => compilation.GetSpecialType(SpecialType.System_Boolean),
        "double" => compilation.GetSpecialType(SpecialType.System_Double),
        "string" => compilation.GetSpecialType(SpecialType.System_String),
        "items" => ItemsType(compilation),
        _ => throw new NotSupportedException("State uses int, bool, double, string or items; arbitrary CLR state cannot cross the UI boundary.")
    };

    private static ITypeSymbol ItemsType(Compilation compilation)
    {
        var items = compilation.GetTypeByMetadataName("DotBoxD.UI.UiListItem");
        var array = compilation.GetTypeByMetadataName("System.Collections.Immutable.ImmutableArray`1");
        return items is not null && array is not null ? array.Construct(items) : compilation.GetSpecialType(SpecialType.System_Object);
    }

}
