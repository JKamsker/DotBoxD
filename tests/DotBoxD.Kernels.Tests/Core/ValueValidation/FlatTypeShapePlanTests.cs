using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Kernels.Sandbox.Values;

namespace DotBoxD.Kernels.Tests.Core.ValueValidation;

// SandboxFlatTypeShapePlan answers flat binding returns before the general checks. Whatever it accepts must measure
// exactly as SandboxValidatedFlatShapeMeter does, and everything else must reach the general checks unchanged, so the
// shape, the first error and its message never depend on which path ran.
public sealed class FlatTypeShapePlanTests
{
    private const string BindingId = "test.binding";

    private static readonly SandboxType Dto = SandboxType.Record(
    [
        SandboxType.String, SandboxType.String, SandboxType.I32, SandboxType.I64, SandboxType.Bool, SandboxType.F64,
        SandboxType.Guid
    ]);

    public static TheoryData<string> Cases() => new(CaseTable.Keys);

    [Theory]
    [MemberData(nameof(Cases))]
    public void Binding_return_measurement_matches_the_flat_meter(string name)
    {
        var (value, type, limits) = CaseTable[name];

        Assert.Equal(Reference(value, type, limits), Actual(value, type, limits));
    }

    [Fact]
    public void Plan_measures_a_flat_dto_like_the_unvalidated_walk()
    {
        var value = DtoValue("bot-7", "label");

        Assert.True(SandboxFlatTypeShapePlan.For(Dto).TryMeasureFlat(value, new ResourceLimits(), out var shape));
        Assert.Equal(SandboxValueShapeMeter.MeasureWithNodes(value).Shape, shape);
    }

    [Theory]
    [InlineData("mistyped field")]
    [InlineData("non-finite number")]
    [InlineData("string too long")]
    [InlineData("string bytes, then length")]
    [InlineData("list too long for the limit")]
    [InlineData("list with scan fuel")]
    [InlineData("empty list")]
    [InlineData("list of the wrong item type")]
    [InlineData("record for a list type")]
    [InlineData("element budget")]
    public void Plan_declines_everything_but_the_clean_case(string name)
    {
        var (value, type, limits) = CaseTable[name];

        Assert.False(SandboxFlatTypeShapePlan.For(type).TryMeasureFlat(value, limits, out _));
    }

    [Fact]
    public void Plan_is_cached_per_type_instance()
    {
        var type = SandboxType.List(SandboxType.I64);

        Assert.Same(SandboxFlatTypeShapePlan.For(type), SandboxFlatTypeShapePlan.For(type));
        Assert.NotSame(SandboxFlatTypeShapePlan.For(type), SandboxFlatTypeShapePlan.For(SandboxType.List(SandboxType.I64)));
    }

    [Fact]
    public void Unknown_type_is_not_known_to_the_plan()
    {
        var unknown = SandboxType.Record([SandboxType.Scalar("Object")]);

        Assert.False(SandboxFlatTypeShapePlan.For(unknown).IsKnown);
        var ex = Assert.Throws<SandboxRuntimeException>(() => SandboxValidatedValueShapeMeter.MeasureBindingReturn(
            SandboxValue.FromRecord([SandboxValue.FromInt32(1)]), unknown, BindingId));
        Assert.Equal(SandboxErrorCode.BindingFailure, ex.Error.Code);
    }

    private static readonly Dictionary<string, (SandboxValue Value, SandboxType Type, ResourceLimits? Limits)> CaseTable =
        new(StringComparer.Ordinal)
        {
            ["dto"] = (DtoValue("dot-17", "near"), Dto, new ResourceLimits()),
            ["dto without limits"] = (DtoValue("dot-17", "near"), Dto, null),
            ["mistyped field"] = (Mistyped(), Dto, new ResourceLimits()),
            ["non-finite number"] = (WithHeat(new F64Value(double.NaN)), Dto, new ResourceLimits()),
            ["string too long"] = (DtoValue("dot-17", "x"), Dto, new ResourceLimits(MaxStringLength: 3)),
            ["string bytes"] = (DtoValue("dot-17", "x"), Dto, new ResourceLimits(MaxTotalStringBytes: 10)),
            ["string bytes, then length"] =
                (DtoValue("aaaa", "bbbbbbbbbb"), Dto, new ResourceLimits(MaxStringLength: 9, MaxTotalStringBytes: 6)),
            ["element budget"] = (DtoValue("a", "b"), Dto, new ResourceLimits(MaxTotalCollectionElements: 6)),
            ["list too long for the limit"] = (Ints(5), SandboxType.List(SandboxType.I32), new ResourceLimits(MaxListLength: 4)),
            ["list of strings"] = (Strings("a", "bb", "ccc"), SandboxType.List(SandboxType.String), new ResourceLimits()),
            ["list of numbers"] = (Numbers(0.5, -2), SandboxType.List(SandboxType.F64), new ResourceLimits()),
            ["list with scan fuel"] = (Ints(62), SandboxType.List(SandboxType.I32), new ResourceLimits()),
            ["empty list"] = (Ints(0), SandboxType.List(SandboxType.I32), new ResourceLimits()),
            ["list of the wrong item type"] = (Ints(2), SandboxType.List(SandboxType.I64), new ResourceLimits()),
            ["record for a list type"] = (DtoValue("a", "b"), SandboxType.List(SandboxType.String), new ResourceLimits()),
        };

    private static Outcome Reference(SandboxValue value, SandboxType type, ResourceLimits? limits)
        => Capture(() =>
        {
            Assert.True(SandboxFlatTypeShapePlan.For(type).IsKnown);
            return SandboxValidatedFlatShapeMeter.TryMeasure(
                    value, type, ValidationFailure.BindingReturn(BindingId), limits, out var shape)
                ? shape
                : SandboxValidatedValueShapeMeter.MeasureBindingReturn(value, type, BindingId, limits);
        });

    private static Outcome Actual(SandboxValue value, SandboxType type, ResourceLimits? limits)
        => Capture(() => SandboxValidatedValueShapeMeter.MeasureBindingReturn(value, type, BindingId, limits));

    private static Outcome Capture(Func<ValueShape> measure)
    {
        try
        {
            return new Outcome(measure(), null, null);
        }
        catch (SandboxRuntimeException ex)
        {
            return new Outcome(null, ex.Error.Code, ex.Error.SafeMessage);
        }
    }

    private static SandboxValue DtoValue(string id, string label)
        => SandboxValue.FromRecord(
        [
            SandboxValue.FromString(id), SandboxValue.FromString(label), SandboxValue.FromInt32(3),
            SandboxValue.FromInt64(4), SandboxValue.FromBool(true), SandboxValue.FromDouble(1.5),
            SandboxValue.FromGuid(Guid.Empty)
        ]);

    private static SandboxValue WithHeat(SandboxValue heat)
        => SandboxValue.FromRecord(
        [
            SandboxValue.FromString("a"), SandboxValue.FromString("b"), SandboxValue.FromInt32(3),
            SandboxValue.FromInt64(4), SandboxValue.FromBool(true), heat, SandboxValue.FromGuid(Guid.Empty)
        ]);

    private static SandboxValue Mistyped()
        => SandboxValue.FromRecord(
        [
            SandboxValue.FromString("a"), SandboxValue.FromInt32(1), SandboxValue.FromInt32(3),
            SandboxValue.FromInt64(4), SandboxValue.FromBool(true), SandboxValue.FromDouble(1.5),
            SandboxValue.FromGuid(Guid.Empty)
        ]);

    private static SandboxValue Ints(int count)
        => SandboxValue.FromList([.. Enumerable.Range(0, count).Select(SandboxValue.FromInt32)], SandboxType.I32);

    private static SandboxValue Strings(params string[] values)
        => SandboxValue.FromList([.. values.Select(SandboxValue.FromString)], SandboxType.String);

    private static SandboxValue Numbers(params double[] values)
        => SandboxValue.FromList([.. values.Select(SandboxValue.FromDouble)], SandboxType.F64);

    private readonly record struct Outcome(ValueShape? Shape, SandboxErrorCode? Code, string? Message);
}
