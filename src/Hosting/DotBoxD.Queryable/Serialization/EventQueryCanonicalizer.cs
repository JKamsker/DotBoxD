using System.Text.Json;
using DotBoxD.Queryable.Ast;

namespace DotBoxD.Queryable.Serialization;

/// <summary>
/// Produces a canonical form of a query so structurally-equivalent queries fingerprint identically.
/// Canonicalization is order-independent for commutative nodes: <see cref="QueryFilterKind.And"/> and
/// <see cref="QueryFilterKind.Or"/> children and <see cref="QueryFilterKind.In"/> values are sorted by
/// their canonical text. It does not reorder operands of non-commutative shapes or attempt logical
/// simplification (left to a later satisfiability pass).
/// </summary>
public static class EventQueryCanonicalizer
{
    /// <summary>Returns a canonicalized copy of <paramref name="document"/>.</summary>
    public static EventQueryDocument Canonicalize(EventQueryDocument document)
        => Canonicalize(document, forFingerprint: false);

    internal static EventQueryDocument Canonicalize(EventQueryDocument document, bool forFingerprint)
    {
        ArgumentNullException.ThrowIfNull(document);
        EventQueryDocumentInvariants.RequireValidShape(document);
        return document with
        {
            Filter = Sort(document.Filter, forFingerprint),
            Projection = QueryAstSnapshot.Projection(document.Projection),
        };
    }

    /// <summary>Returns a canonicalized copy of <paramref name="filter"/>.</summary>
    public static QueryFilter Canonicalize(QueryFilter filter)
    {
        ArgumentNullException.ThrowIfNull(filter);
        QueryFilterInvariants.RequireValidShape(filter);
        return Sort(filter, forFingerprint: false);
    }

    private static QueryFilter Sort(QueryFilter filter, bool forFingerprint)
    {
        switch (filter.Kind)
        {
            case QueryFilterKind.And:
            case QueryFilterKind.Or:
                var children = SortChildren(filter.Children, forFingerprint);
                return new QueryFilter { Kind = filter.Kind, Children = Array.AsReadOnly(children) };
            case QueryFilterKind.Not:
                return QueryFilter.Not(Sort(filter.Children[0], forFingerprint));
            case QueryFilterKind.In:
                var values = filter.Values
                    .OrderBy(v => v.Kind)
                    .ThenBy(v => v.ToCanonicalText(), StringComparer.Ordinal)
                    .ToArray();
                return new QueryFilter
                {
                    Kind = QueryFilterKind.In,
                    Field = filter.Field,
                    IgnoreCase = filter.IgnoreCase,
                    Values = new QueryValueSnapshot(values),
                };
            case QueryFilterKind.MatchAll:
                return QueryFilter.MatchAll;
            default:
                return QueryAstSnapshot.Filter(filter);
        }
    }

    private static QueryFilter[] SortChildren(IReadOnlyList<QueryFilter> children, bool forFingerprint)
    {
        if (children.Count != 2)
        {
            Func<QueryFilter, QueryFilter> sort = forFingerprint
                ? static child => Sort(child, forFingerprint: true)
                : static child => Sort(child, forFingerprint: false);
            return children.Select(sort).OrderBy(QueryFingerprint.CanonicalText, StringComparer.Ordinal).ToArray();
        }

        var left = Sort(children[0], forFingerprint);
        var right = Sort(children[1], forFingerprint);

        // QueryFilterJsonConverter writes kind first. Only skip serializing the
        // subtrees when fingerprinting, where the final JSON write still checks
        // malformed strings and excessive nesting. Keep input order on ties.
        var order = forFingerprint && left.Kind != right.Kind
            ? string.CompareOrdinal(KindTokens[left.Kind], KindTokens[right.Kind])
            : string.CompareOrdinal(QueryFingerprint.CanonicalText(left), QueryFingerprint.CanonicalText(right));
        return order <= 0 ? [left, right] : [right, left];
    }

    private static readonly Dictionary<QueryFilterKind, string> KindTokens = Enum.GetValues<QueryFilterKind>()
        .ToDictionary(kind => kind, kind => JsonSerializer.Serialize(kind, EventQueryJson.Options));
}
