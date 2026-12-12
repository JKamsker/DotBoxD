using DotBoxD.Queryable.Ast;
using DotBoxD.Queryable.Planning;
using Xunit.Abstractions;

namespace DotBoxD.Kernels.Tests.Queryable;

[Collection(AllocationMeasurementCollection.Name)]
public sealed class EventQueryPlannerAllocationTests(ITestOutputHelper output)
{
    [Theory]
    [Trait("Category", "AllocationMeasurement")]
    [InlineData(QueryValueKind.Integer, QueryComparisonOperator.Equal, true, true)]
    [InlineData(QueryValueKind.Integer, QueryComparisonOperator.GreaterThan, true, false)]
    [InlineData(QueryValueKind.Integer, QueryComparisonOperator.NotEqual, false, false)]
    [InlineData(QueryValueKind.Guid, QueryComparisonOperator.Equal, false, true)]
    public void Single_comparison_needs_no_conjunction_buffers(
        QueryValueKind kind, QueryComparisonOperator op, bool indexed, bool routed)
    {
        var value = kind == QueryValueKind.Guid ? QueryValue.FromGuid(Guid.Empty) : QueryValue.FromInteger(42);
        var filter = QueryFilter.Compare("Id", op, value);
        var predicate = new IndexedPredicate { Path = filter.Field, Operator = op, Value = value };
        EventQueryPlan Direct() => new()
        {
            IndexedPredicates = indexed ? [predicate] : [],
            RoutingKeys = routed ? [predicate] : [],
            ResidualFilter = indexed ? null : filter,
            Coverage = indexed ? IndexCoverage.Full : IndexCoverage.None,
        };

        var expected = Direct();
        var actual = EventQueryPlanner.Plan(filter);
        Assert.Equal(expected.IndexedPredicates, actual.IndexedPredicates);
        Assert.Equal(expected.RoutingKeys, actual.RoutingKeys);
        Assert.Equal(expected.Coverage, actual.Coverage);
        Assert.Same(expected.ResidualFilter, actual.ResidualFilter);

        var direct = Measure(Direct);
        var planned = Measure(() => EventQueryPlanner.Plan(filter));
        output.WriteLine($"Allocated bytes per plan: direct {direct}, planner {planned}.");
        // Direct reuses a prebuilt predicate. Allow the planner to allocate its own.
        Assert.InRange(planned, 0, direct + 64);
    }

    [Fact]
    public void Single_membership_snapshots_mutable_candidates_and_revalidates_on_each_call()
    {
        var candidates = new List<QueryValue> { QueryValue.FromInteger(42) };
        var filter = QueryFilter.In("Id", []) with { Values = candidates.AsReadOnly() };
        var document = new EventQueryDocument { EventName = "Event", Filter = filter, Projection = QueryProjection.Identity };

        var plan = EventQueryPlanner.Plan(document);
        candidates[0] = null!;

        Assert.Equal(42, Assert.Single(plan.ResidualFilter!.Values).Integer);
        Assert.Throws<InvalidOperationException>(() => EventQueryPlanner.Plan(document));
    }

    [Fact]
    public void A_lone_nested_conjunction_in_the_residual_still_flattens()
    {
        var indexed = QueryFilter.Compare("Id", QueryComparisonOperator.Equal, QueryValue.FromInteger(42));
        var leaf = QueryFilter.Compare("Name", QueryComparisonOperator.NotEqual, QueryValue.FromString("old"));
        var nested = new QueryFilter { Kind = QueryFilterKind.And, Children = [leaf] };
        var filter = new QueryFilter { Kind = QueryFilterKind.And, Children = [indexed, nested] };

        var plan = EventQueryPlanner.Plan(filter);

        Assert.Equal(IndexCoverage.Partial, plan.Coverage);
        Assert.Same(leaf, plan.ResidualFilter);
    }

    private static long Measure(Func<EventQueryPlan> plan)
    {
        const int iterations = 1_000;
        for (var i = 0; i < iterations; i++)
        {
            _ = plan();
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < iterations; i++)
        {
            _ = plan();
        }

        return (GC.GetAllocatedBytesForCurrentThread() - before) / iterations;
    }
}
