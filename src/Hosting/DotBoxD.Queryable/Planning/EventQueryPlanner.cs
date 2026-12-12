using DotBoxD.Queryable.Ast;

namespace DotBoxD.Queryable.Planning;

/// <summary>
/// Extracts an <see cref="EventQueryPlan"/> from a filter AST. The planner recognizes a conjunction (or a
/// single leaf) of scalar comparisons. Equality over a <em>host-indexable</em> kind (bool/integer/number/string)
/// and range comparisons over a numeric (integer/number) kind become index-covered predicates; equality over <em>any</em> non-null kind —
/// including the exact kinds (Guid/Decimal/UnsignedInteger/Timestamp) the host index vocabulary cannot carry —
/// becomes a routing key for the in-process dispatcher's own equality index. Anything not host-indexable
/// (negations, string matches, set membership, disjunction/nesting, and the exact kinds) stays in the residual
/// filter so the host re-verifies it. Filters that are not a conjunction of leaves are treated as fully residual.
/// </summary>
public static class EventQueryPlanner
{
    /// <summary>Plans the filter of a document.</summary>
    public static EventQueryPlan Plan(EventQueryDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        EventQueryDocumentInvariants.RequireValidShape(document);
        return Plan(document.Filter);
    }

    /// <summary>Plans a filter AST into index-covered predicates plus a residual.</summary>
    public static EventQueryPlan Plan(QueryFilter filter)
    {
        ArgumentNullException.ThrowIfNull(filter);
        QueryFilterInvariants.RequireValidShape(filter);

        if (filter.Kind == QueryFilterKind.MatchAll)
        {
            return new EventQueryPlan
            {
                IndexedPredicates = [],
                RoutingKeys = [],
                ResidualFilter = null,
                Coverage = IndexCoverage.Full,
            };
        }

        if (filter.Kind == QueryFilterKind.And)
        {
            return PlanConjunction(filter.Children);
        }

        // A single term needs no conjunction lists. EventQueryPlan still snapshots each input.
        if (TryHostIndex(filter, out var predicate))
        {
            IReadOnlyList<IndexedPredicate> indexed = [predicate];
            return new EventQueryPlan
            {
                IndexedPredicates = indexed,
                RoutingKeys = predicate.IsEquality ? indexed : [],
                ResidualFilter = null,
                Coverage = IndexCoverage.Full,
            };
        }

        return new EventQueryPlan
        {
            IndexedPredicates = [],
            RoutingKeys = TryRoutingKey(filter, out var route) ? [route] : [],
            ResidualFilter = filter,
            Coverage = IndexCoverage.None,
        };
    }

    private static EventQueryPlan PlanConjunction(IReadOnlyList<QueryFilter> terms)
    {
        var indexed = new List<IndexedPredicate>();
        var routing = new List<IndexedPredicate>();
        var residual = new List<QueryFilter>();

        foreach (var term in terms)
        {
            AddTerm(term, indexed, routing, residual);
        }

        return new EventQueryPlan
        {
            IndexedPredicates = indexed,
            RoutingKeys = routing,
            ResidualFilter = residual switch
            {
                [] => null,
                // Public initializers can nest an And that the factory would flatten.
                [var only] when only.Kind != QueryFilterKind.And => only,
                _ => QueryFilter.And(residual),
            },
            Coverage = Coverage(indexed, residual),
        };
    }

    private static void AddTerm(
        QueryFilter term,
        ICollection<IndexedPredicate> indexed,
        ICollection<IndexedPredicate> routing,
        ICollection<QueryFilter> residual)
    {
        // Host-indexable predicates feed the host index AND are fully covered there; everything else stays
        // residual so the host re-verifies it. Equality of any non-null kind still becomes a routing key
        // for the dispatcher's own index, even when the host cannot carry that kind.
        if (TryHostIndex(term, out var hostPredicate))
        {
            indexed.Add(hostPredicate);
            if (hostPredicate.IsEquality)
            {
                routing.Add(hostPredicate);
            }

            return;
        }

        if (TryRoutingKey(term, out var routeKey))
        {
            routing.Add(routeKey);
        }

        residual.Add(term);
    }

    private static IndexCoverage Coverage(
        IReadOnlyCollection<IndexedPredicate> indexed,
        IReadOnlyCollection<QueryFilter> residual)
    {
        if (residual.Count == 0)
        {
            return IndexCoverage.Full;
        }

        return indexed.Count == 0 ? IndexCoverage.None : IndexCoverage.Partial;
    }

    // A host-indexable predicate: a non-ignore-case comparison whose value kind the host index vocabulary
    // accepts (bool/int/long/double/string) under equality, or a numeric (int/long/double) range.
    private static bool TryHostIndex(QueryFilter term, out IndexedPredicate predicate)
    {
        predicate = null!;
        if (term.Kind != QueryFilterKind.Compare || term.Value is null || term.IgnoreCase)
        {
            return false;
        }

        if (!IsHostIndexableKind(term.Value.Kind) || !IsIndexableOperator(term.Operator))
        {
            return false;
        }

        // String and boolean ranges stay residual: the query comparer orders strings ordinally and never
        // matches a boolean ordering, so a host index cannot be trusted to fully cover those terms.
        if (term.Value.Kind is QueryValueKind.String or QueryValueKind.Boolean &&
            term.Operator != QueryComparisonOperator.Equal)
        {
            return false;
        }

        predicate = new IndexedPredicate
        {
            Path = term.Field,
            Operator = term.Operator,
            Value = term.Value,
        };
        return true;
    }

    // Equality over any non-null kind is routable through the dispatcher's own composite index, independent of
    // the host index vocabulary — so Guid/Decimal/UnsignedInteger/Timestamp equality still gets prefiltering.
    private static bool TryRoutingKey(QueryFilter term, out IndexedPredicate predicate)
    {
        predicate = null!;
        if (term.Kind != QueryFilterKind.Compare ||
            term.Value is null ||
            term.IgnoreCase ||
            term.Value.Kind == QueryValueKind.Null ||
            term.Operator != QueryComparisonOperator.Equal)
        {
            return false;
        }

        predicate = new IndexedPredicate
        {
            Path = term.Field,
            Operator = term.Operator,
            Value = term.Value,
        };
        return true;
    }

    // The value kinds the host index (DotBoxD.Plugins EventIndexMatcher) can carry. The exact kinds
    // (Guid/Decimal/UnsignedInteger/Timestamp) and Null are excluded — they route in-process only.
    private static bool IsHostIndexableKind(QueryValueKind kind) => kind switch
    {
        QueryValueKind.Boolean or
            QueryValueKind.Integer or
            QueryValueKind.Number or
            QueryValueKind.String => true,
        _ => false,
    };

    private static bool IsIndexableOperator(QueryComparisonOperator op) => op switch
    {
        QueryComparisonOperator.Equal => true,
        QueryComparisonOperator.GreaterThan => true,
        QueryComparisonOperator.GreaterThanOrEqual => true,
        QueryComparisonOperator.LessThan => true,
        QueryComparisonOperator.LessThanOrEqual => true,
        _ => false,
    };
}
