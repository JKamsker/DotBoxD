using DotBoxD.Queryable.Ast;
using DotBoxD.Queryable.Execution;
using DotBoxD.Queryable.Serialization;

namespace DotBoxD.Kernels.Tests.Queryable;

[Collection(AllocationMeasurementCollection.Name)]
public sealed class QueryFloatingMembershipTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Category", "AllocationMeasurement")]
    public void Replayed_floating_lists_do_not_box_typed_values(bool includeNull)
    {
        var values = Enumerable.Range(0, 256).Select(i => QueryValue.FromNumber(i + 0.25)).ToArray();
        if (includeNull)
        {
            values[0] = QueryValue.Null;
        }

        var document = EventQueryDocument.Create("Reading", QueryFilter.In("Value", values), QueryProjection.Identity);
        var replay = EventQueryJson.Deserialize(EventQueryJson.Serialize(document));
        var compiled = QueryFilterCompiler.Compile(replay.Filter, new MemberValueReader(typeof(Sample<double>)));
        var hit = new Sample<double>(255.25);
        var miss = new Sample<double>(-0.25);
        for (var i = 0; i < 10_000; i++)
        {
            _ = compiled(hit);
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        var hits = 0;
        for (var i = 0; i < 10_000; i++)
        {
            hits += compiled((i & 1) == 0 ? hit : miss) ? 1 : 0;
        }

        var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(5_000, hits);
        Assert.Equal(0, bytes);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Floating_candidates_keep_the_interpreters_double_domain(bool includeNull)
    {
        var values = new[] { -0d, 0.1, 0.25, 9007199254740992d, ulong.MaxValue, double.Epsilon, double.MaxValue, 0.25 }
            .Select(QueryValue.FromNumber).ToList();
        if (includeNull)
        {
            values.Insert(0, QueryValue.Null);
        }

        var filter = QueryFilter.In("Value", values);
        Check<double?>(null, -0d, 0d, double.NaN, double.PositiveInfinity, double.NegativeInfinity, double.Epsilon);
        Check(0.1f, 0.25f, float.NaN);
        Check(0.1m, decimal.MaxValue);
        Check(9007199254740993L, 9007199254740994L);
        Check(ulong.MaxValue, ulong.MaxValue - 1);
        Check<Code?>(Code.Last, Code.None, null);
        Check<object?>(null, false, "0.25", '0', 0.1m, Code.Last, Guid.Empty, DateTime.UnixEpoch);

        void Check<T>(params T[] samples)
        {
            foreach (var reader in new[] { new MemberValueReader(typeof(Sample<T>)), new MemberValueReader() })
            {
                var compiled = QueryFilterCompiler.Compile(filter, reader);
                foreach (var value in samples)
                {
                    var row = new Sample<T>(value);
                    Assert.Equal(QueryFilterEvaluator.Evaluate(filter, row, reader), compiled(row));
                }
            }
        }
    }

    [Fact]
    public void Mixed_lists_do_not_round_exact_candidates_to_double()
    {
        var values = Enumerable.Repeat(QueryValue.FromNumber(0.5), 8).ToArray();
        values[0] = QueryValue.FromInteger(9007199254740993);
        var compiled = QueryFilterCompiler.Compile(QueryFilter.In("Value", values), new MemberValueReader(typeof(Sample<long>)));
        Assert.False(compiled(new Sample<long>(9007199254740992)));
        Assert.True(compiled(new Sample<long>(9007199254740993)));
    }

    [Fact]
    public void Custom_conversions_still_run_once_per_non_null_candidate_until_a_match()
    {
        var values = Enumerable.Repeat(QueryValue.FromNumber(2.5), 8).ToArray();
        values[1] = QueryValue.Null;
        var compiled = QueryFilterCompiler.Compile(QueryFilter.In("Value", values), new MemberValueReader(typeof(Sample<object>)));
        var value = new ChangingValue();
        Assert.True(compiled(new Sample<object>(value)));
        Assert.Equal(2, value.Conversions);
    }

    [Fact]
    public void Mutable_floating_candidates_remain_live_after_compilation()
    {
        var values = Enumerable.Repeat(QueryValue.FromNumber(0.5), 8).ToList();
        var filter = QueryFilter.In("Value", []) with { Values = values.AsReadOnly() };
        var compiled = QueryFilterCompiler.Compile(filter, new MemberValueReader(typeof(Sample<double>)));
        var sample = new Sample<double>(1.5);
        Assert.False(compiled(sample));
        values[0] = QueryValue.FromNumber(1.5);
        Assert.True(compiled(sample));
    }

    private sealed record Sample<T>(T Value);
    private enum Code : ulong { None, Last = ulong.MaxValue }

    private sealed class ChangingValue : IConvertible
    {
        public int Conversions { get; private set; }
        public double ToDouble(IFormatProvider? provider) => ++Conversions + 0.5;
        public TypeCode GetTypeCode() => TypeCode.Object;
        public bool ToBoolean(IFormatProvider? provider) => throw new NotSupportedException();
        public byte ToByte(IFormatProvider? provider) => throw new NotSupportedException();
        public char ToChar(IFormatProvider? provider) => throw new NotSupportedException();
        public DateTime ToDateTime(IFormatProvider? provider) => throw new NotSupportedException();
        public decimal ToDecimal(IFormatProvider? provider) => throw new NotSupportedException();
        public short ToInt16(IFormatProvider? provider) => throw new NotSupportedException();
        public int ToInt32(IFormatProvider? provider) => throw new NotSupportedException();
        public long ToInt64(IFormatProvider? provider) => throw new NotSupportedException();
        public sbyte ToSByte(IFormatProvider? provider) => throw new NotSupportedException();
        public float ToSingle(IFormatProvider? provider) => throw new NotSupportedException();
        public string ToString(IFormatProvider? provider) => throw new NotSupportedException();
        public object ToType(Type conversionType, IFormatProvider? provider) => throw new NotSupportedException();
        public ushort ToUInt16(IFormatProvider? provider) => throw new NotSupportedException();
        public uint ToUInt32(IFormatProvider? provider) => throw new NotSupportedException();
        public ulong ToUInt64(IFormatProvider? provider) => throw new NotSupportedException();
    }
}
