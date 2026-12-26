using Microsoft.CodeAnalysis;

namespace DotBoxD.Plugins.Analyzer.Analysis;

internal enum EnumerableOperatorKind
{
    /// <summary>May walk an unbounded part of the source before it returns one result.</summary>
    Scan,

    /// <summary>Copies an unbounded part of the source into a buffer or collection.</summary>
    Materialization,

    /// <summary>Pulls a bounded number of source items per result, like a <c>foreach</c> in the kernel.</summary>
    Streaming
}

/// <summary>Classifies every <c>System.Linq.Enumerable</c> operator by how much of its source one result consumes.</summary>
internal static class EnumerableOperatorMatrix
{
    private static readonly HashSet<string> StreamingNames = new(StringComparer.Ordinal)
    {
        "Append", "AsEnumerable", "Cast", "DefaultIfEmpty", "Empty", "Index", "InfiniteSequence", "Prepend",
        "Range", "Repeat", "Select", "Sequence", "TakeWhile", "TryGetNonEnumeratedCount", "Zip"
    };

    private static readonly HashSet<string> MaterializationNames = new(StringComparer.Ordinal)
    {
        "AggregateBy", "Chunk", "CountBy", "Distinct", "DistinctBy", "Except", "ExceptBy", "GroupBy", "GroupJoin",
        "Intersect", "IntersectBy", "Join", "LeftJoin", "Order", "OrderBy", "OrderByDescending", "OrderDescending",
        "Reverse", "RightJoin", "Shuffle", "SkipLast", "TakeLast", "ThenBy", "ThenByDescending", "ToArray",
        "ToDictionary", "ToHashSet", "ToList", "ToLookup", "Union", "UnionBy"
    };

    public static EnumerableOperatorKind Classify(IMethodSymbol method)
    {
        if (StreamingNames.Contains(method.Name) || IsTakeByCount(method))
        {
            return EnumerableOperatorKind.Streaming;
        }

        // Everything else is a scan: the known scanning operators, Concat (a retained chain of them grows without
        // bound), and any operator from a newer runtime, so that a new one is reported until it is classified.
        return MaterializationNames.Contains(method.Name)
            ? EnumerableOperatorKind.Materialization
            : EnumerableOperatorKind.Scan;
    }

    // Take(Range) can skip a prefix or buffer a suffix, so only the count overload streams.
    private static bool IsTakeByCount(IMethodSymbol method)
        => method.Name == "Take" &&
           method.Parameters[method.Parameters.Length - 1].Type.SpecialType == SpecialType.System_Int32;
}
