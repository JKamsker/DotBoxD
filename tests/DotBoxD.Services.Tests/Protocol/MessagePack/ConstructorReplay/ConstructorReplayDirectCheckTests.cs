using System.Buffers;
using System.Reflection;
using DotBoxD.Codecs.MessagePack;
using MessagePack;
using Xunit;

namespace DotBoxD.Services.Tests.Protocol.MessagePack.ConstructorReplay;

public sealed class ConstructorReplayDirectCheckTests
{
    [Fact]
    public void Hot_collection_dto_keeps_its_wire_bytes_and_stops_round_tripping()
    {
        var serializer = new MessagePackRpcSerializer();
        var value = new CollectionsDto(
            [1, 2], ["a", null!], [1.5m], 7, new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc));
        var expected = MessagePackSerializer.Serialize(value, serializer.Options);
        var writer = Warm(serializer, value);
        var constructorCalls = CollectionsDto.ConstructorCalls;

        serializer.Serialize(writer, value);

        Assert.True(HasDirectCheck<CollectionsDto>());
        Assert.Equal(expected, writer.WrittenSpan.ToArray());
        Assert.Equal(constructorCalls + 1, CollectionsDto.ConstructorCalls);
    }

    [Fact]
    public void Null_and_empty_collections_pass_the_direct_check()
    {
        var serializer = new MessagePackRpcSerializer();
        _ = Warm(serializer, new CollectionsDto([1], ["a"], [1m], 7, default));
        var calls = CollectionsDto.ConstructorCalls;

        serializer.Serialize(new ArrayBufferWriter<byte>(), new CollectionsDto([], [], [], null, default));
        serializer.Serialize(new ArrayBufferWriter<byte>(), new CollectionsDto(null!, null!, null!, null, default));

        Assert.Equal(calls + 4, CollectionsDto.ConstructorCalls);
    }

    [Fact]
    public void Constructor_that_mutates_its_argument_cannot_change_the_value_being_sent()
    {
        var serializer = new MessagePackRpcSerializer();
        MutatingDto.Mutates = false;
        var value = new MutatingDto([1, 2]);
        var writer = Warm(serializer, value);
        Assert.True(HasDirectCheck<MutatingDto>());
        MutatingDto.Mutates = true;

        var exception = Assert.Throws<MessagePackSerializationException>(
            () => serializer.Serialize(writer, value));

        Assert.Contains(nameof(MutatingDto), exception.Message);
        Assert.Equal([1, 2], value.Values);
        Assert.Equal(0, writer.WrittenCount);
    }

    [Fact]
    public void Changed_date_kind_fails_closed_after_warmup()
    {
        var serializer = new MessagePackRpcSerializer();
        var writer = Warm(serializer, new KindDto([1], new DateTime(5, DateTimeKind.Utc)));
        Assert.True(HasDirectCheck<KindDto>());

        Assert.Throws<MessagePackSerializationException>(
            () => serializer.Serialize(writer, new KindDto([1], new DateTime(5, DateTimeKind.Local))));
    }

    [Fact]
    public void Shapes_the_direct_check_cannot_see_keep_the_round_trip()
    {
        var serializer = new MessagePackRpcSerializer();
        _ = Warm(serializer, new SetterDto([1]) { Extra = 3 });
        _ = Warm(serializer, new CallbackDto([1]));
        _ = Warm(serializer, new MutableElementDto([[1]]));

        Assert.False(HasDirectCheck<SetterDto>());
        Assert.False(HasDirectCheck<CallbackDto>());
        Assert.False(HasDirectCheck<MutableElementDto>());
    }

    [Theory]
    [InlineData(0.0, -0.0, false)]
    [InlineData(double.NaN, double.NaN, true)]
    public void Equality_compares_floating_point_bits(double left, double right, bool expected)
    {
        Assert.Equal(expected, ConstructorReplayValues.EqualScalar(left, right));
        Assert.Equal(expected, ConstructorReplayValues.EqualArray([left], [right]));
    }

    [Fact]
    public void Equality_separates_values_with_different_wire_bytes()
    {
        var offset = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        Assert.False(ConstructorReplayValues.EqualScalar(1.0m, 1.00m));
        Assert.True(ConstructorReplayValues.EqualScalar(offset, offset));
        Assert.False(ConstructorReplayValues.EqualArray([offset], [offset.ToOffset(TimeSpan.FromHours(1))]));
        Assert.False(ConstructorReplayValues.EqualNullable<int>(null, 0));
        Assert.False(ConstructorReplayValues.EqualList([1], [1, 2]));
        Assert.False(ConstructorReplayValues.EqualList([1], [2]));
        Assert.False(ConstructorReplayValues.EqualArray([1], [1, 2]));
        Assert.False(ConstructorReplayValues.EqualArray(null, Array.Empty<int>()));
    }

    private static ArrayBufferWriter<byte> Warm<T>(MessagePackRpcSerializer serializer, T value)
    {
        var writer = new ArrayBufferWriter<byte>();
        for (var i = 0; i < SerializedConstructorReplay.CompilationThreshold; i++)
        {
            serializer.Serialize(writer, value);
            writer.Clear();
        }

        return writer;
    }

    private static bool HasDirectCheck<T>()
    {
        var field = typeof(ConstructorReplayGuard).GetField(
            "_serializedReplay",
            BindingFlags.NonPublic | BindingFlags.Instance)!;
        var replay = Assert.IsType<SerializedConstructorReplay>(
            field.GetValue(ConstructorReplayTestSupport.GetGuard(typeof(T))));
        return replay.HasDirectCheck;
    }

    public sealed class CollectionsDto
    {
        public CollectionsDto(int[] ids, List<string> names, IReadOnlyList<decimal> prices, int? parent, DateTime at)
        {
            ConstructorCalls++;
            Ids = ids;
            Names = names;
            Prices = prices;
            Parent = parent;
            At = at;
        }

        public static int ConstructorCalls { get; private set; }

        public int[] Ids { get; }

        public List<string> Names { get; }

        public IReadOnlyList<decimal> Prices { get; }

        public int? Parent { get; }

        public DateTime At { get; }

        public int Count => Ids?.Length ?? 0;
    }

    public sealed class MutatingDto
    {
        public MutatingDto(List<int> values)
        {
            if (Mutates)
            {
                values.Add(3);
            }

            Values = values;
        }

        public static bool Mutates { get; set; }

        public List<int> Values { get; }
    }

    public sealed class KindDto(int[] values, DateTime at)
    {
        public int[] Values { get; } = values;

        public DateTime At { get; } = at.Kind switch
        {
            // Never settles, so every replay changes the kind but not the ticks.
            DateTimeKind.Local => new DateTime(at.Ticks, DateTimeKind.Unspecified),
            DateTimeKind.Unspecified => new DateTime(at.Ticks, DateTimeKind.Utc),
            _ => at,
        };
    }

    public sealed class SetterDto(int[] values)
    {
        public int[] Values { get; } = values;

        public int Extra { get; set; }
    }

    public sealed class CallbackDto(int[] values) : IMessagePackSerializationCallbackReceiver
    {
        public int[] Values { get; } = values;

        public void OnBeforeSerialize()
        {
        }

        public void OnAfterDeserialize()
        {
        }
    }

    public sealed class MutableElementDto(int[][] values)
    {
        public int[][] Values { get; } = values;
    }
}
