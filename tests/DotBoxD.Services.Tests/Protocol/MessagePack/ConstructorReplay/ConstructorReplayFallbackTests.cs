using System.Buffers;
using System.Reflection;
using DotBoxD.Codecs.MessagePack;
using MessagePack;
using MessagePack.Resolvers;
using Xunit;

namespace DotBoxD.Services.Tests.Protocol.MessagePack.ConstructorReplay;

public sealed class ConstructorReplayFallbackTests
{
    [Fact]
    public void Complex_polymorphic_replay_compares_serialized_values_not_references()
    {
        var serializer = new MessagePackRpcSerializer();
        ComplexStableBaseDto value = new ComplexStableDto([1, 2, 3]);
        var writer = new ArrayBufferWriter<byte>();

        serializer.Serialize(writer, value);
        var roundTrip = serializer.Deserialize<ComplexStableBaseDto>(writer.WrittenMemory);

        Assert.Equal([1, 2, 3], roundTrip.Values);
        Assert.NotEqual(0, writer.WrittenCount);
        Assert.Null(ConstructorReplayTestSupport.GetValidator(value.GetType()));
    }

    [Fact]
    public void Complex_polymorphic_mismatch_fails_before_writing_destination()
    {
        var serializer = new MessagePackRpcSerializer();
        ComplexChangingBaseDto value = new ComplexChangingDto([1, 2], changesValues: true);
        var writer = new ArrayBufferWriter<byte>();
        writer.Write(new byte[] { 0x91, 0x2a });
        var initialBytes = writer.WrittenSpan.ToArray();

        var exception = Assert.Throws<MessagePackSerializationException>(
            () => serializer.Serialize(writer, value));

        Assert.Contains(nameof(ComplexChangingDto), exception.Message);
        Assert.Equal(initialBytes, writer.WrittenSpan.ToArray());
    }

    [Fact]
    public void Nonvisible_polymorphic_shape_remains_reflective_and_fails_closed()
    {
        var serializer = MessagePackRpcSerializer.CreateWithResolver(ContractlessStandardResolverAllowPrivate.Instance);
        NonvisibleBaseDto stable = new NonvisibleDto(7, changesValue: false);
        var writer = ConstructorReplayTestSupport.Warm(serializer, stable);
        NonvisibleBaseDto changing = new NonvisibleDto(7, changesValue: true);
        var type = stable.GetType();
        var constructor = Assert.Single(type.GetConstructors());
        var properties = constructor.GetParameters()
            .Select(parameter => Assert.IsAssignableFrom<PropertyInfo>(type.GetProperty(
                parameter.Name!,
                BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase)))
            .ToArray();

        var exception = Assert.Throws<MessagePackSerializationException>(
            () => serializer.Serialize(writer, changing));

        Assert.False(ConstructorReplayValidatorCompiler.CanCompile(
            constructor,
            properties,
            properties));
        Assert.Null(ConstructorReplayTestSupport.GetValidator(type));
        Assert.Contains(nameof(NonvisibleDto), exception.Message);
    }

    [Fact]
    public void Changed_value_under_a_settable_member_fails_closed()
    {
        Assert.Equal(0, Assert.Single(RoundTrip(new OrderDto(["a"]) { Lines = [new LineDto(0)] }).Lines).Cents);
        AssertFailsClosed(new OrderDto(["a"]) { Lines = [new LineDto(5)] });

        // The formatter with private access cannot be predicted.
        Assert.Equal(0, Assert.Single(RoundTrip(new PrivateOrderDto(1) { Lines = [new LineDto(0)] }).Lines).Cents);
        AssertFailsClosed(new PrivateOrderDto(1) { Lines = [new LineDto(5)] });
    }

    [Fact]
    public void Swapped_values_are_not_mistaken_for_a_reordered_collection()
    {
        Assert.Equal(1, RoundTrip(new SwappingDto(1, 1)).First);
        AssertFailsClosed(new SwappingDto(1, 2));
        AssertFailsClosed(new HiddenSwapDto(1, 2));
        AssertFailsClosed(new OrderDto(["a"]) { Pair = new SwappingDto(1, 2) });
        AssertFailsClosed(new PrivateTagsDto(["a"]) { Pair = new SwappingDto(1, 2) });
    }

    [Fact]
    public void Private_constructor_is_validated_for_scalar_values()
    {
        var serializer = MessagePackRpcSerializer.CreateWithResolver(ContractlessStandardResolverAllowPrivate.Instance);
        var writer = new ArrayBufferWriter<byte>();

        serializer.Serialize(writer, new PrivateScalarDto(0));

        Assert.Throws<MessagePackSerializationException>(() => serializer.Serialize(writer, new PrivateScalarDto(5)));
    }

    [Fact]
    public void Constructor_that_boxes_its_argument_is_predicted()
    {
        Assert.NotNull(ConstructorReplayShape.TryCreate(typeof(BoxedIdDto))!.Constructor);
        Assert.Equal(3, RoundTrip(new BoxedIdDto(3)).Id);
    }

    private static void AssertFailsClosed<T>(T value)
    {
        var exception = Assert.Throws<MessagePackSerializationException>(
            () => new MessagePackRpcSerializer().Serialize(new ArrayBufferWriter<byte>(), value));
        Assert.Contains("constructor-bound get-only values", exception.Message);
    }

    private static T RoundTrip<T>(T value)
    {
        var serializer = new MessagePackRpcSerializer();
        var writer = new ArrayBufferWriter<byte>();
        serializer.Serialize(writer, value);
        return serializer.Deserialize<T>(writer.WrittenMemory);
    }

    public sealed class OrderDto(IReadOnlyList<string> tags)
    {
        public IReadOnlyList<string> Tags { get; } = tags;

        public List<LineDto> Lines { get; set; } = [];

        public SwappingDto? Pair { get; set; }
    }

    [MessagePackObject(AllowPrivate = true)]
    public sealed partial class PrivateOrderDto(long id)
    {
        [IgnoreMember]
        private int _reads;

        [Key(0)]
        public long Id { get; } = id;

        [Key(1)]
        public List<LineDto> Lines { get; set; } = [];

        public int CountRead() => ++_reads;
    }

    [MessagePackObject(AllowPrivate = true)]
    public sealed partial class SwappingDto(int first, int second)
    {
        [IgnoreMember]
        private int _reads;

        [Key(0)]
        public int First { get; } = second;

        [Key(1)]
        public int Second { get; } = first;

        public int CountRead() => ++_reads;
    }

    [MessagePackObject(AllowPrivate = true)]
    public sealed partial class PrivateTagsDto(List<string> tags)
    {
        [IgnoreMember]
        private int _reads;

        [Key(0)]
        public List<string> Tags { get; } = tags;

        [Key(1)]
        public SwappingDto? Pair { get; set; }

        public int CountRead() => ++_reads;
    }

    // The swapped values are not public, so they cannot be compared one by one.
    [MessagePackObject(AllowPrivate = true)]
    public sealed partial class HiddenSwapDto(int first, int second)
    {
        [Key(0)]
        private readonly int _first = second;

        [Key(1)]
        private readonly int _second = first;

        [IgnoreMember]
        public int Sum => _first + _second;
    }

    // The public constructor keeps the value, but a formatter with private access picks the longer one.
    public sealed class PrivateScalarDto
    {
        public PrivateScalarDto(int id) => Id = id;

        private PrivateScalarDto(int id, int extra)
        {
            Id = id * 2;
            Extra = extra;
        }

        public int Id { get; }

        public int Extra { get; set; }
    }

    [MessagePackObject]
    public sealed class LineDto(int cents)
    {
        [Key(0)]
        public int Cents { get; } = cents * 100;
    }

    public sealed class BoxedIdDto(IComparable id)
    {
        public int Id { get; } = (int)id;
    }

    public class ComplexStableBaseDto
    {
        public ComplexStableBaseDto(int[] values) => Values = values;

        public int[] Values { get; }
    }

    public sealed class ComplexStableDto : ComplexStableBaseDto
    {
        public ComplexStableDto(int[] values) : base(values.ToArray()) { }
    }

    public class ComplexChangingBaseDto
    {
        public ComplexChangingBaseDto(int[] values, bool changesValues)
        {
            Values = values;
            ChangesValues = changesValues;
        }

        public int[] Values { get; }

        public bool ChangesValues { get; }
    }

    public sealed class ComplexChangingDto : ComplexChangingBaseDto
    {
        public ComplexChangingDto(int[] values, bool changesValues)
            : base(changesValues ? [.. values, 1] : values.ToArray(), changesValues)
        {
        }
    }

    private class NonvisibleBaseDto
    {
        public NonvisibleBaseDto(int id, bool changesValue)
        {
            Id = id;
            ChangesValue = changesValue;
        }

        public int Id { get; }

        public bool ChangesValue { get; }
    }

    private sealed class NonvisibleDto : NonvisibleBaseDto
    {
        public NonvisibleDto(int id, bool changesValue)
            : base(changesValue ? id + 1 : id, changesValue)
        {
        }
    }
}
