using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Kernels.Sandbox.Values;

namespace DotBoxD.Kernels.Tests.Core.ValueValidation;

// Small all-scalar records and lists skip the general walks when their shape is measured for list.add and when a
// kernel's return value is type-checked. The shortcuts must agree with the general walks exactly.
public sealed class FlatValueShortcutTests
{
    private static readonly SandboxType Row = SandboxType.Record(
        [SandboxType.String, SandboxType.I32, SandboxType.Bool, SandboxType.F64, SandboxType.Guid]);

    public static TheoryData<int> FieldCounts => new() { 1, 5, 61 };

    [Theory]
    [MemberData(nameof(FieldCounts))]
    public void Flat_record_shape_matches_the_general_walk(int fields)
    {
        var value = SandboxValue.FromRecord(
            Enumerable.Range(0, fields)
                .Select(i => i % 2 == 0 ? SandboxValue.FromString(new string('x', i)) : SandboxValue.FromInt32(i))
                .ToArray());

        Assert.True(SandboxFlatValueShape.TryMeasure(value, out var info));

        var general = SandboxValueShapeMeter.MeasureWithNodes(value);
        Assert.Equal(general.Shape, info.Shape);
        Assert.Equal(general.Nodes, info.Nodes);
    }

    [Fact]
    public void Flat_shape_leaves_lists_nested_and_larger_records_to_the_general_walk()
    {
        var nested = SandboxValue.FromRecord([RowValue("a")]);
        var tooWide = SandboxValue.FromRecord(Enumerable.Range(0, 62).Select(SandboxValue.FromInt32).ToArray());
        var list = SandboxValue.FromList([SandboxValue.FromInt32(1)], SandboxType.I32);

        Assert.False(SandboxFlatValueShape.TryMeasure(nested, out _));
        Assert.False(SandboxFlatValueShape.TryMeasure(tooWide, out _));
        Assert.False(SandboxFlatValueShape.TryMeasure(list, out _));
        Assert.False(SandboxFlatValueShape.TryMeasure(SandboxValue.FromString("scalar"), out _));
    }

    [Fact]
    public void Rows_list_validates_including_a_repeated_row()
    {
        var row = RowValue("a");
        var rows = SandboxValue.FromList([row, RowValue("b"), row], Row);

        SandboxValueValidator.RequireType(rows, SandboxType.List(Row), "bad rows");
        SandboxValueValidator.RequireType(row, Row, "bad row");
    }

    [Fact]
    public void Row_with_a_mistyped_field_fails_like_the_general_walk()
    {
        var bad = SandboxValue.FromRecord(
        [
            SandboxValue.FromString("x"),
            SandboxValue.FromString("not an int"),
            SandboxValue.FromBool(true),
            SandboxValue.FromDouble(1),
            SandboxValue.FromGuid(Guid.Empty)
        ]);

        AssertRejected(bad, Row);
        AssertRejected(SandboxValue.FromRecord([bad]), SandboxType.Record([Row]));
    }

    [Fact]
    public void Row_with_the_wrong_arity_or_a_list_of_the_wrong_item_type_is_rejected()
    {
        AssertRejected(SandboxValue.FromRecord([SandboxValue.FromString("x")]), Row);
        AssertRejected(
            SandboxValue.FromList([SandboxValue.FromInt32(1)], SandboxType.I32),
            SandboxType.List(SandboxType.String));
        AssertRejected(SandboxValue.FromList([RowValue("a")], Row), SandboxType.List(SandboxType.String));
    }

    private static void AssertRejected(SandboxValue value, SandboxType expected)
    {
        var ex = Assert.Throws<SandboxRuntimeException>(() =>
            SandboxValueValidator.RequireType(value, expected, SandboxErrorCode.ValidationError, "bad value"));

        Assert.Equal(SandboxErrorCode.ValidationError, ex.Error.Code);
        Assert.Equal("bad value", ex.Error.SafeMessage);
    }

    private static SandboxValue RowValue(string id)
        => SandboxValue.FromRecord(
        [
            SandboxValue.FromString(id),
            SandboxValue.FromInt32(id.Length),
            SandboxValue.FromBool(true),
            SandboxValue.FromDouble(0.5),
            SandboxValue.FromGuid(Guid.Empty)
        ]);
}
