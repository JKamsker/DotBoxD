using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Kernels.Sandbox.Values;

namespace DotBoxD.Kernels.Tests.Core.ValueValidation;

// Binding returns of flat records/lists take a fast path in SandboxValidatedValueShapeMeter. It must produce
// the same shape, the same first error and the same scan fuel as the general walk.
public sealed class FlatShapeMeterTests
{
    private static readonly SandboxType Dto = SandboxType.Record(
        [SandboxType.String, SandboxType.I32, SandboxType.Bool, SandboxType.F64, SandboxType.Guid]);

    [Fact]
    public void Flat_record_shape_matches_the_unvalidated_walk()
    {
        var value = DtoValue("bot-7");

        var shape = SandboxValidatedValueShapeMeter.MeasureBindingReturn(value, Dto, "test.binding");

        Assert.Equal(SandboxValueShapeMeter.MeasureWithNodes(value).Shape, shape);
    }

    [Fact]
    public void Flat_list_shape_matches_the_unvalidated_walk()
    {
        var value = SandboxValue.FromList(
            [SandboxValue.FromString("a"), SandboxValue.FromString("bcd")],
            SandboxType.String);

        var shape = SandboxValidatedValueShapeMeter.MeasureBindingReturn(
            value,
            SandboxType.List(SandboxType.String),
            "test.binding");

        Assert.Equal(SandboxValueShapeMeter.MeasureWithNodes(value).Shape, shape);
    }

    [Fact]
    public void Flat_record_with_a_mistyped_field_reports_the_binding()
    {
        var value = SandboxValue.FromRecord(
        [
            SandboxValue.FromString("x"),
            SandboxValue.FromString("not an int"),
            SandboxValue.FromBool(true),
            SandboxValue.FromDouble(1),
            SandboxValue.FromGuid(Guid.Empty)
        ]);

        var ex = Assert.Throws<SandboxRuntimeException>(() =>
            SandboxValidatedValueShapeMeter.MeasureBindingReturn(value, Dto, "test.binding"));

        Assert.Equal(SandboxErrorCode.BindingFailure, ex.Error.Code);
        Assert.Contains("test.binding", ex.Error.SafeMessage, StringComparison.Ordinal);
    }

    [Fact]
    public void Flat_record_with_the_wrong_arity_reports_the_binding()
    {
        var value = SandboxValue.FromRecord([SandboxValue.FromString("x")]);

        var ex = Assert.Throws<SandboxRuntimeException>(() =>
            SandboxValidatedValueShapeMeter.MeasureBindingReturn(value, Dto, "test.binding"));

        Assert.Equal(SandboxErrorCode.BindingFailure, ex.Error.Code);
    }

    [Fact]
    public void Flat_record_field_still_honours_string_limits()
    {
        var ex = Assert.Throws<SandboxRuntimeException>(() =>
            SandboxValidatedValueShapeMeter.MeasureBindingReturn(
                DtoValue("too long"),
                Dto,
                "test.binding",
                new ResourceLimits(MaxStringLength: 3)));

        Assert.Equal(SandboxErrorCode.QuotaExceeded, ex.Error.Code);
    }

    // The general walk charges one scan fuel when it pops its 64th frame; a list of n scalars pops n + 2.
    [Theory]
    [InlineData(61, 0)]
    [InlineData(62, 1)]
    public void Flat_list_scan_fuel_matches_the_general_walk(int count, long expectedFuel)
    {
        var items = Enumerable.Range(0, count).Select(SandboxValue.FromInt32).ToArray();
        var meter = new ResourceMeter(new ResourceLimits(MaxFuel: 1_000));

        SandboxValidatedValueShapeMeter.MeasureBindingReturn(
            SandboxValue.FromList(items, SandboxType.I32),
            SandboxType.List(SandboxType.I32),
            "test.binding",
            meter.Limits,
            meter: meter);

        Assert.Equal(expectedFuel, meter.FuelUsed);
    }

    private static SandboxValue DtoValue(string id)
        => SandboxValue.FromRecord(
        [
            SandboxValue.FromString(id),
            SandboxValue.FromInt32(3),
            SandboxValue.FromBool(true),
            SandboxValue.FromDouble(1.5),
            SandboxValue.FromGuid(Guid.Empty)
        ]);
}
