namespace DotBoxD.Queryable.Ast;

internal static class QueryAstSnapshot
{
    public static QueryFilter Filter(QueryFilter filter) => filter.HasDefaultCollections ? filter : filter with
    {
        Values = filter.Values.Count == 0
            ? []
            : filter.Values as QueryValueSnapshot ?? new QueryValueSnapshot([.. filter.Values]),
        Children = SnapshotChildren(filter.Children),
    };

    public static QueryProjection Projection(QueryProjection projection) => projection with
    {
        Fields = Array.AsReadOnly([.. projection.Fields]),
    };

    private static IReadOnlyList<QueryFilter> SnapshotChildren(IReadOnlyList<QueryFilter> children)
    {
        if (children.Count == 0)
        {
            return [];
        }

        var snapshot = new QueryFilter[children.Count];
        for (var i = 0; i < children.Count; i++)
        {
            snapshot[i] = Filter(children[i]);
        }

        return Array.AsReadOnly(snapshot);
    }
}
