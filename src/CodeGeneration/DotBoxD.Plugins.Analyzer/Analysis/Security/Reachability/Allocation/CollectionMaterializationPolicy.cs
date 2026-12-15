using Microsoft.CodeAnalysis;

namespace DotBoxD.Plugins.Analyzer.Analysis;

internal static class CollectionMaterializationPolicy
{
    private const string EnumerableTypeName = "System.Linq.Enumerable";
    private const string FrozenSetTypeName = "System.Collections.Frozen.FrozenSet";
    private const string ImmutableDictionaryTypeName = "System.Collections.Immutable.ImmutableDictionary";
    private const string ImmutableListTypeName = "System.Collections.Immutable.ImmutableList";
    private const string ListTypeName = "System.Collections.Generic.List<T>";
    private static readonly HashSet<string> EnumerableMaterializationMethodNames = new(StringComparer.Ordinal)
    {
        "AggregateBy",
        "Chunk",
        "Except",
        "ExceptBy",
        "GroupJoin",
        "Intersect",
        "IntersectBy",
        "Join",
        "LeftJoin",
        "Order",
        "OrderBy",
        "OrderByDescending",
        "OrderDescending",
        "Reverse",
        "RightJoin",
        "Shuffle",
        "SkipLast",
        "TakeLast",
        "ToArray",
        "ToHashSet",
        "ToList",
        "ToLookup",
        "Union",
        "UnionBy"
    };
    private static readonly IReadOnlyDictionary<string, string> ListDisplayNames =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["ConvertAll"] = "System.Collections.Generic.List.ConvertAll",
            ["Find"] = "System.Collections.Generic.List.Find",
            ["GetRange"] = "System.Collections.Generic.List.GetRange",
            ["LastIndexOf"] = "System.Collections.Generic.List.LastIndexOf",
            ["FindIndex"] = "System.Collections.Generic.List.FindIndex",
            ["FindLastIndex"] = "System.Collections.Generic.List.FindLastIndex",
            ["RemoveAt"] = "System.Collections.Generic.List.RemoveAt",
            ["RemoveRange"] = "System.Collections.Generic.List.RemoveRange",
            ["Reverse"] = "System.Collections.Generic.List.Reverse"
        };

    public static bool TryGetDisplayName(IMethodSymbol method, string typeName, out string forbidden)
    {
        if (TryGetEnumerableDisplayName(method, typeName, out forbidden))
        {
            return true;
        }

        return TryGetCollectionDisplayName(method, typeName, out forbidden);
    }

    private static bool TryGetEnumerableDisplayName(IMethodSymbol method, string typeName, out string forbidden)
    {
        if (IsEnumerableMaterialization(method, typeName))
        {
            forbidden = $"System.Linq.Enumerable.{method.Name}";
            return true;
        }

        forbidden = null!;
        return false;
    }

    private static bool TryGetCollectionDisplayName(IMethodSymbol method, string typeName, out string forbidden)
        => TryGetStaticCollectionDisplayName(method, typeName, out forbidden) ||
           TryGetListDisplayName(method, typeName, out forbidden);

    private static bool TryGetStaticCollectionDisplayName(IMethodSymbol method, string typeName, out string forbidden)
    {
        forbidden = (method.Name, typeName) switch
        {
            ("ToFrozenSet", FrozenSetTypeName) when method.IsStatic =>
                "System.Collections.Frozen.FrozenSet.ToFrozenSet",
            ("ToImmutableList", ImmutableListTypeName) when method.IsStatic =>
                "System.Collections.Immutable.ImmutableList.ToImmutableList",
            ("ToImmutableDictionary", ImmutableDictionaryTypeName) when method.IsStatic =>
                "System.Collections.Immutable.ImmutableDictionary.ToImmutableDictionary",
            _ => null!
        };

        return forbidden is not null;
    }

    private static bool TryGetListDisplayName(IMethodSymbol method, string typeName, out string forbidden)
    {
        if (method.IsStatic ||
            !string.Equals(typeName, ListTypeName, StringComparison.Ordinal))
        {
            forbidden = null!;
            return false;
        }

        return ListDisplayNames.TryGetValue(method.Name, out forbidden!);
    }

    private static bool IsEnumerableMaterialization(IMethodSymbol method, string typeName)
        => method is { IsStatic: true } && FrameworkCollectionIdentity.IsFrameworkType(method.ContainingType) &&
           EnumerableMaterializationMethodNames.Contains(method.Name) &&
           string.Equals(typeName, EnumerableTypeName, StringComparison.Ordinal);
}
