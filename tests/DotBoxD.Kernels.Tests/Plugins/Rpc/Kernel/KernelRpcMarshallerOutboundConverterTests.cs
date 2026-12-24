using DotBoxD.Kernels.Sandbox;
using DotBoxD.Plugins.Runtime.Rpc;

namespace DotBoxD.Kernels.Tests.Plugins.Rpc;

// Host bindings marshal every return through KernelRpcMarshaller.OutboundConverterFor. It must behave exactly
// like ToSandboxValue: same values, same exceptions, same messages.
[Collection(AllocationMeasurementCollection.Name)]
[Trait(AllocationMeasurementCollection.TraitName, AllocationMeasurementCollection.TraitValue)]
public sealed class KernelRpcMarshallerOutboundConverterTests
{
    public enum Mood
    {
        Calm,
        Angry
    }

    public sealed record FlatDto(string Id, int X, long Ticks, bool Alive, double Speed, Guid Key);

    public sealed record MixedDto(string Name, Mood Mood, List<int> Scores, int? Bonus, FlatDto Inner);

    public sealed class ThrowingDto
    {
        public int Ok { get; set; } = 1;

        public int Broken
        {
            get => throw new InvalidOperationException("boom");
            set => _ = value;
        }
    }

    [Fact]
    public void Flat_dto_converts_like_ToSandboxValue()
        => AssertSameAsGeneric(new FlatDto("a", 1, 2, true, 1.5, Guid.NewGuid()));

    [Fact]
    public void Dto_with_nested_and_enum_fields_converts_like_ToSandboxValue()
        => AssertSameAsGeneric(new MixedDto("n", Mood.Angry, [1, 2], null, new FlatDto("b", 3, 4, false, 0, Guid.Empty)));

    [Fact]
    public void List_of_dtos_converts_like_ToSandboxValue()
        => AssertSameAsGeneric(new List<FlatDto> { new("a", 1, 2, true, 1.5, Guid.Empty), new("b", 2, 3, false, 2.5, Guid.Empty) });

    [Fact]
    public void Scalars_convert_like_ToSandboxValue()
    {
        AssertSameAsGeneric("id");
        AssertSameAsGeneric(42);
        AssertSameAsGeneric(42L);
        AssertSameAsGeneric(true);
        AssertSameAsGeneric(1.5);
        AssertSameAsGeneric(2.5f);
        AssertSameAsGeneric(Guid.NewGuid());
        AssertSameAsGeneric(TimeSpan.FromSeconds(3));
        AssertSameAsGeneric(new DateOnly(2026, 12, 21));
    }

    [Fact]
    public void List_of_ids_converts_like_ToSandboxValue()
        => AssertSameAsGeneric(new List<string> { "a", "bb", "" });

    [Fact]
    public void Null_scalar_fails_like_ToSandboxValue()
    {
        var expected = Assert.Throws<ArgumentNullException>(() => KernelRpcMarshaller.ToSandboxValue(null, typeof(string)));
        var actual = Assert.Throws<ArgumentNullException>(() => KernelRpcMarshaller.OutboundConverterFor(typeof(string))(null));

        Assert.Equal(expected.Message, actual.Message);
    }

    [Fact]
    public void Non_finite_double_fails_like_ToSandboxValue()
    {
        var expected = Assert.Throws<ArgumentOutOfRangeException>(() =>
            KernelRpcMarshaller.ToSandboxValue(double.NaN, typeof(double)));
        var actual = Assert.Throws<ArgumentOutOfRangeException>(() =>
            KernelRpcMarshaller.OutboundConverterFor(typeof(double))(double.NaN));

        Assert.Equal(expected.Message, actual.Message);
    }

    [Fact]
    public void Null_string_field_fails_like_ToSandboxValue()
        => AssertSameFailure(new FlatDto(null!, 1, 2, true, 1.5, Guid.Empty));

    [Fact]
    public void Null_list_element_fails_like_ToSandboxValue()
        => AssertSameFailure(new List<FlatDto> { null! });

    [Fact]
    public void Throwing_getter_fails_like_ToSandboxValue()
    {
        var expected = Assert.Throws<NotSupportedException>(() =>
            KernelRpcMarshaller.ToSandboxValue(new ThrowingDto(), typeof(ThrowingDto)));
        var actual = Assert.Throws<NotSupportedException>(() =>
            KernelRpcMarshaller.OutboundConverterFor(typeof(ThrowingDto))(new ThrowingDto()));

        Assert.Equal(expected.Message, actual.Message);
        Assert.Equal("boom", actual.InnerException?.Message);
    }

    [Fact]
    public void Null_top_level_value_fails_like_ToSandboxValue()
    {
        Assert.Throws<ArgumentNullException>(() => KernelRpcMarshaller.ToSandboxValue(null, typeof(FlatDto)));
        Assert.Throws<ArgumentNullException>(() => KernelRpcMarshaller.OutboundConverterFor(typeof(FlatDto))(null));
    }

    // Guards against the converter silently falling back to the generic path: the compiled DTO converter
    // reads fields typed, so it must not box them the way the generic path does.
    [Fact]
    public void Flat_dto_converter_allocates_less_than_ToSandboxValue()
    {
        var dto = new FlatDto("a", 100_000, 2, true, 1.5, Guid.Empty);
        var convert = KernelRpcMarshaller.OutboundConverterFor(typeof(FlatDto));
        _ = convert(dto);
        _ = KernelRpcMarshaller.ToSandboxValue(dto, typeof(FlatDto));

        var compiled = AllocatedBy(() => convert(dto));
        var generic = AllocatedBy(() => KernelRpcMarshaller.ToSandboxValue(dto, typeof(FlatDto)));

        Assert.True(compiled < generic, $"compiled converter allocated {compiled} B, generic path {generic} B");
    }

    private static void AssertSameAsGeneric<T>(T value)
    {
        var expected = KernelRpcMarshaller.ToSandboxValue(value, typeof(T));
        var actual = KernelRpcMarshaller.OutboundConverterFor(typeof(T))(value);

        Assert.Equal(expected, actual);
        Assert.Equal(expected.Type, actual.Type);
    }

    private static void AssertSameFailure<T>(T value)
    {
        var expected = Assert.Throws<NotSupportedException>(() => KernelRpcMarshaller.ToSandboxValue(value, typeof(T)));
        var actual = Assert.Throws<NotSupportedException>(() => KernelRpcMarshaller.OutboundConverterFor(typeof(T))(value));

        Assert.Equal(expected.Message, actual.Message);
    }

    private static long AllocatedBy(Func<SandboxValue> action)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 100; i++)
        {
            _ = action();
        }

        return GC.GetAllocatedBytesForCurrentThread() - before;
    }
}
