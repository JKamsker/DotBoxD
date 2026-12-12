using DotBoxD.Queryable.Ast;
using DotBoxD.Queryable.Execution;
using DotBoxD.Queryable.Serialization;

namespace DotBoxD.Kernels.Tests.Queryable;

[Collection(AllocationMeasurementCollection.Name)]
public sealed class QueryTypedMembershipTests
{
    [Theory]
    [InlineData(nameof(Row.Id), false)]
    [InlineData(nameof(Row.Id), true)]
    [InlineData(nameof(Row.Optional), true)]
    [InlineData(nameof(Row.Code), true)]
    [InlineData(nameof(Row.Cost), true)]
    [InlineData(nameof(Row.Rate), true)]
    [InlineData(nameof(Row.Key), true)]
    [Trait("Category", "AllocationMeasurement")]
    public void Compiled_membership_uses_typed_values_without_boxing(string path, bool includeNull)
    {
        var row = new Row(7);
        var values = Enumerable.Range(0, 8).Select(i => path == nameof(Row.Key)
            ? QueryValue.FromGuid(new Guid(i, 0, 0, new byte[8]))
            : QueryValue.FromInteger(i)).ToArray();
        if (includeNull)
        {
            values[0] = QueryValue.Null;
        }

        var document = EventQueryDocument.Create("Row", QueryFilter.In(path, values), QueryProjection.Identity);
        var compiled = QueryFilterCompiler.Compile(document.Filter, new MemberValueReader(typeof(Row)));
        for (var i = 0; i < 20_000; i++)
        {
            _ = compiled(row);
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        var hits = 0;
        for (var i = 0; i < 10_000; i++)
        {
            hits += compiled(row) ? 1 : 0;
        }

        var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(10_000, hits);
        Assert.Equal(0, bytes);
    }

    [Theory]
    [InlineData(nameof(Row.Optional))]
    [InlineData(nameof(Row.Key))]
    [InlineData(nameof(Row.Label))]
    [InlineData(nameof(Row.Code))]
    public void Null_candidates_survive_replay_without_impersonating_default_values(string path)
    {
        var candidates = Enumerable.Range(1, 8).Select(i => path switch
        {
            nameof(Row.Key) => QueryValue.FromGuid(new Guid(i, 0, 0, new byte[8])),
            nameof(Row.Label) => QueryValue.FromString($"item-{i}"),
            _ => QueryValue.FromInteger(i),
        }).ToArray();
        var filter = QueryFilter.In(path, [QueryValue.Null, .. candidates, QueryValue.Null], ignoreCase: true);
        var document = EventQueryDocument.Create("Row", filter, QueryProjection.Identity);
        var replay = EventQueryJson.Deserialize(EventQueryJson.Serialize(document));
        foreach (var reader in new[] { new MemberValueReader(typeof(Row)), new MemberValueReader() })
        {
            var compiled = QueryFilterCompiler.Compile(replay.Filter, reader);
            foreach (var row in new[] { new Row(0), new Row(8), new Row(9), new Row(-1) })
            {
                Assert.Equal(QueryFilterEvaluator.Evaluate(filter, row, reader), compiled(row));
            }
        }
    }

    [Fact]
    public void Typed_numeric_lookup_preserves_exact_and_floating_domains()
    {
        var filter = QueryFilter.In("Value", [
            QueryValue.Null, QueryValue.FromInteger(-1), QueryValue.FromInteger(long.MinValue),
            QueryValue.FromUnsignedInteger(ulong.MaxValue), QueryValue.FromDecimal(decimal.MaxValue),
            QueryValue.FromDecimal(1.25m), QueryValue.FromInteger(9007199254740993), QueryValue.FromInteger(255),
        ]);
        Check((sbyte)-1);
        Check(byte.MaxValue);
        Check((short)-1);
        Check(ushort.MaxValue);
        Check(uint.MaxValue);
        Check(long.MinValue);
        Check(9007199254740992L);
        Check(9007199254740992d);
        Check(1.25f);
        Check(double.NaN);
        Check(double.PositiveInfinity);
        Check(ulong.MaxValue);
        Check(ulong.MaxValue - 1);
        Check(decimal.MaxValue);
        Check<Codes?>(Codes.Last);
        Check<Codes?>(null);

        void Check<T>(T value)
        {
            var sample = new Sample<T>(value);
            var reader = new MemberValueReader(typeof(Sample<T>));
            var compiled = QueryFilterCompiler.Compile(filter, reader);
            Assert.Equal(QueryFilterEvaluator.Evaluate(filter, sample, reader), compiled(sample));
        }
    }

    [Fact]
    public void Only_null_candidates_match_only_missing_values()
    {
        var filter = QueryFilter.In("Optional", Enumerable.Repeat(QueryValue.Null, 8).ToArray());
        var compiled = QueryFilterCompiler.Compile(filter, new MemberValueReader(typeof(Row)));
        Assert.True(compiled(new Row(-1)));
        Assert.False(compiled(new Row(0)));
    }

    private sealed record Sample<T>(T Value);
    private enum Codes : ulong { None, Last = ulong.MaxValue }

    private sealed record Row(int Id)
    {
        public int? Optional => Id < 0 ? null : Id;
        public Codes Code => (Codes)Id;
        public decimal Cost => Id;
        public double Rate => Id;
        public Guid Key { get; } = new(Id, 0, 0, new byte[8]);
        public string? Label => Id < 0 ? null : $"ITEM-{Id}";
    }
}
