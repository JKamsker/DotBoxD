using DotBoxD.Queryable.Ast;
using DotBoxD.Queryable.Serialization;

namespace DotBoxD.Kernels.Tests.Queryable;

public sealed class QueryCanonicalSnapshotTests
{
    [Fact]
    public void Sorting_does_not_make_an_immutable_document_writable()
    {
        var document = EventQueryDocument.Create("Event", QueryFilter.And([
            QueryFilter.In("Id", [QueryValue.FromInteger(2), QueryValue.FromInteger(1)]),
            QueryFilter.MatchAll,
        ]), QueryProjection.Identity);

        var sorted = EventQueryCanonicalizer.Canonicalize(document);
        var membership = Assert.Single(sorted.Filter.Children, c => c.Kind == QueryFilterKind.In);

        Assert.Equal(1, membership.Values[0].Integer);
        Assert.Throws<NotSupportedException>(() => ((IList<QueryValue>)membership.Values)[0] = QueryValue.Null);
        Assert.Throws<NotSupportedException>(() => ((IList<QueryFilter>)sorted.Filter.Children)[0] = QueryFilter.MatchAll);
        Assert.Equal(QueryFingerprint.Compute(document), QueryFingerprint.Compute(sorted));
    }

    [Fact]
    public void Canonical_copy_is_independent_of_caller_owned_projection_fields()
    {
        var fields = new List<QueryProjectionField> { QueryProjectionField.FromMember("Id", "Id") };
        var document = new EventQueryDocument
        {
            EventName = "Event",
            Filter = QueryFilter.MatchAll,
            Projection = new QueryProjection { Kind = QueryProjectionKind.Construct, TypeName = "View", Fields = fields },
        };

        var sorted = EventQueryCanonicalizer.Canonicalize(document);
        fields.Clear();

        Assert.Equal("Id", Assert.Single(sorted.Projection.Fields).Name);
    }

    [Fact]
    public void Canonicalizing_a_filter_cannot_discard_extra_negation_operands()
    {
        var filter = QueryFilter.Not(QueryFilter.MatchAll) with
        {
            Children = [QueryFilter.MatchAll, QueryFilter.Not(QueryFilter.MatchAll)],
        };

        Assert.Throws<InvalidOperationException>(() => EventQueryCanonicalizer.Canonicalize(filter));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Null_filter_lists_raise_shape_diagnostics(bool children)
    {
        var filter = children
            ? QueryFilter.MatchAll with { Children = null! }
            : QueryFilter.MatchAll with { Values = null! };

        var error = Assert.Throws<InvalidOperationException>(() =>
            EventQueryDocument.Create("Event", filter, QueryProjection.Identity));

        Assert.Contains(children ? "Children" : "Values", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Null_projection_fields_raise_shape_diagnostics()
    {
        var projection = QueryProjection.Identity with { Fields = null! };
        var error = Assert.Throws<InvalidOperationException>(() =>
            EventQueryDocument.Create("Event", QueryFilter.MatchAll, projection));

        Assert.Contains("Fields", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Id", "Id", true)]
    [InlineData("Id", null, false)]
    [InlineData("Id", "Id..Value", false)]
    [InlineData(" ", "Id", false)]
    public void Projection_field_shape_is_checked_when_the_document_is_created(string name, string? path, bool constant)
    {
        var field = new QueryProjectionField { Name = name, Path = path, Constant = constant ? QueryValue.Null : null };
        var projection = QueryProjection.Construct("View", [field]);

        Assert.Throws<InvalidOperationException>(() => EventQueryDocument.Create("Event", QueryFilter.MatchAll, projection));
    }
}
