using DotBoxD.Queryable.Ast;

namespace DotBoxD.Queryable.Text;

/// <summary>
/// A small, portable text DSL for the filter AST — a human-authorable and non-.NET-client-friendly form
/// that round-trips with <see cref="QueryFilter"/>. Grammar (precedence low→high): <c>or</c> (<c>or</c>/
/// <c>||</c>), <c>and</c> (<c>and</c>/<c>&amp;&amp;</c>), <c>not</c> (<c>not</c>/<c>!</c>), then a parenthesized
/// group or a leaf. A leaf is <c>path op value</c>, <c>path in [v, …]</c>, or <c>*</c> (match-all). An
/// operator may be prefixed with <c>~</c> for case-insensitive matching.
/// Whole numbers use signed 64-bit integers, then unsigned 64-bit integers for larger positive values.
/// Use <c>u</c> to specify unsigned integers and <c>m</c> for exact fixed-point decimals. A decimal
/// point or exponent without a suffix denotes a finite double. Out-of-range integers and decimals
/// that would require rounding are rejected.
/// </summary>
public static class QueryText
{
    private static readonly IReadOnlyDictionary<QueryComparisonOperator, string> OperatorTokens =
        new Dictionary<QueryComparisonOperator, string>
        {
            [QueryComparisonOperator.Equal] = "==",
            [QueryComparisonOperator.NotEqual] = "!=",
            [QueryComparisonOperator.GreaterThan] = ">",
            [QueryComparisonOperator.GreaterThanOrEqual] = ">=",
            [QueryComparisonOperator.LessThan] = "<",
            [QueryComparisonOperator.LessThanOrEqual] = "<=",
            [QueryComparisonOperator.StringContains] = "contains",
            [QueryComparisonOperator.StringStartsWith] = "startswith",
            [QueryComparisonOperator.StringEndsWith] = "endswith"
        };

    private static readonly Dictionary<string, QueryComparisonOperator> OperatorsByToken =
        OperatorTokens.ToDictionary(static pair => pair.Value, static pair => pair.Key, StringComparer.Ordinal);

    /// <summary>Formats a filter as DSL text.</summary>
    public static string Format(QueryFilter filter)
    {
        ArgumentNullException.ThrowIfNull(filter);
        return QueryTextWriter.Write(filter);
    }

    /// <summary>Parses DSL text into a filter AST.</summary>
    public static QueryFilter Parse(string text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        return QueryTextParser.Parse(text);
    }

    internal static string OperatorToken(QueryComparisonOperator op)
        => OperatorTokens.TryGetValue(op, out var token)
            ? token
            : throw new ArgumentOutOfRangeException(nameof(op), op, "Unknown operator.");

    internal static bool TryParseOperator(ReadOnlySpan<char> token, out QueryComparisonOperator op)
        => OperatorsByToken.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(token, out op);
}
