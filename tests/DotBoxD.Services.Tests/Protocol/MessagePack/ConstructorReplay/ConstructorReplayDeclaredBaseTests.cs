using System.Buffers;
using DotBoxD.Codecs.MessagePack;
using MessagePack;
using MessagePack.Formatters;
using MessagePack.Resolvers;
using Xunit;

namespace DotBoxD.Services.Tests.Protocol.MessagePack.ConstructorReplay;

/// <summary>Cases where the prediction for a type has to give way to what the receiver really does.</summary>
public sealed class ConstructorReplayDeclaredBaseTests
{
    private readonly MessagePackRpcSerializer _serializer = new();

    [Fact]
    public void Subclass_with_an_unrelated_constructor_is_sent_as_its_base() =>
        Assert.Equal(5, RoundTrip<UserDto>(new CachedUserDto(new Uri("http://x"), 5)).Id);

    [Fact]
    public void Subclass_with_a_field_bound_constructor_is_sent_as_its_base() =>
        Assert.Equal(5, RoundTrip<UserDto>(new FieldUserDto(5, "note")).Id);

    [Fact]
    public void Subclass_of_a_keyed_contract_is_checked_as_its_base()
    {
        var failure = RoundTrip<FailureDto>(new NotFoundDto("Order"));

        Assert.Equal("Order not found", failure.Message);
        Assert.Equal(404, failure.Code);
        Assert.Equal([1, 2], RoundTrip<ItemsDto>(new ExtraItemsDto([1, 2], "x")).Items);
        Assert.Throws<MessagePackSerializationException>(
            () => _serializer.Serialize<FailureDto>(new ArrayBufferWriter<byte>(), new ShoutingDto("loud!")));
    }

    [Fact]
    public void Subclass_with_extra_members_is_checked_as_its_base()
    {
        Assert.Equal([1, 2], RoundTrip<ListDto>(new NamedListDto([1, 2], "x")).Items);
        Assert.Equal([1, 2], RoundTrip<ListDto>(new TaggedListDto([1, 2]) { Tag = "x" }).Items);
    }

    [Fact]
    public void Serializer_with_a_custom_nullable_formatter_keeps_the_round_trip()
    {
        var serializer = MessagePackRpcSerializer.CreateWithResolver(CompositeResolver.Create(
            [new StaticNullableFormatter<int>(new CappedFormatter())],
            [StandardResolver.Instance]));
        Send(_serializer, new OptionalDto(1), SerializedConstructorReplay.CompilationThreshold);
        Assert.True(ConstructorReplayTestSupport.HasDirectCheck<OptionalDto>());

        Assert.Throws<MessagePackSerializationException>(
            () => serializer.Serialize(new ArrayBufferWriter<byte>(), new OptionalDto(200)));
    }

    [Fact]
    public void Reordered_settable_collection_does_not_reject_unchanged_get_only_values()
    {
        var value = new BagDto(5);
        value.Items.Add(1);
        value.Items.Add(2);

        Assert.Equal(5, RoundTrip(value).Id);

        var changing = new BagDto(-5);
        Assert.Throws<MessagePackSerializationException>(
            () => _serializer.Serialize(new ArrayBufferWriter<byte>(), changing));
    }

    [Fact]
    public void Overridden_keyed_property_is_predicted()
    {
        Assert.Null(ConstructorReplayShape.TryCreate(typeof(PingDto)));
        Assert.Equal(3, RoundTrip(new PingDto { Count = 3 }).Count);
    }

    [Fact]
    public void Keyed_member_dropped_by_the_selected_constructor_fails_closed() =>
        Assert.Throws<MessagePackSerializationException>(
            () => _serializer.Serialize(new ArrayBufferWriter<byte>(), new ReportDto([1, 2], 3)));

    [Fact]
    public void Short_string_key_is_predicted_by_member_name()
    {
        Assert.Equal("a", RoundTrip(new ShortKeyDto("a")).Name);
        Assert.NotNull(ConstructorReplayShape.TryCreate(typeof(ShortKeyDto))!.Constructor);
    }

    [Fact]
    public void Serializer_with_a_custom_element_formatter_does_not_retire_the_direct_check()
    {
        var value = new SharedCheckDto([1]);
        Send(_serializer, value, SerializedConstructorReplay.CompilationThreshold);
        Assert.True(ConstructorReplayTestSupport.HasDirectCheck<SharedCheckDto>());

        Send(MessagePackRpcSerializer.CreateWithResolver(CompositeResolver.Create(new IntFormatter())), value, 100);

        Assert.True(ConstructorReplayTestSupport.HasDirectCheck<SharedCheckDto>());
    }

    [Fact]
    public void Array_formatter_that_loses_date_kind_keeps_the_round_trip()
    {
        var serializer = MessagePackRpcSerializer.CreateWithResolver(CompositeResolver.Create(
            [NativeDateTimeFormatter.Instance],
            [StandardResolver.Instance]));
        Send(serializer, new DatesDto([]), SerializedConstructorReplay.CompilationThreshold);

        Assert.Throws<MessagePackSerializationException>(() => serializer.Serialize(
            new ArrayBufferWriter<byte>(),
            new DatesDto([new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Unspecified)])));
    }

    private T RoundTrip<T>(T value)
    {
        var writer = new ArrayBufferWriter<byte>();
        _serializer.Serialize(writer, value);
        return _serializer.Deserialize<T>(writer.WrittenMemory);
    }

    private static void Send<T>(MessagePackRpcSerializer serializer, T value, int count)
    {
        for (var i = 0; i < count; i++)
        {
            serializer.Serialize(new ArrayBufferWriter<byte>(), value);
        }
    }

    public class UserDto(int id)
    {
        public int Id { get; } = id;
    }

    public sealed class CachedUserDto(Uri source, int number) : UserDto(number)
    {
        public string ReadOrigin() => source.Host;
    }

    public sealed class FieldUserDto : UserDto
    {
#pragma warning disable CA1051 // The public field is the shape under test.
        public readonly string Note;
#pragma warning restore CA1051

        public FieldUserDto(int id, string note)
            : base(id) => Note = note + "!";
    }

    [MessagePackObject]
    public class FailureDto(string message, int code)
    {
        [Key(0)]
        public string Message { get; } = message.Length == 0 ? "empty" : message + (message[^1] == '!' ? "!" : "");

        [Key(1)]
        public int Code { get; } = code;
    }

    public sealed class NotFoundDto(string resource) : FailureDto(resource + " not found", 404);

    public sealed class ShoutingDto(string message) : FailureDto(message, 500);

    public class ListDto(List<int> items)
    {
        public List<int> Items { get; } = items;
    }

    public sealed class NamedListDto(List<int> items, string name) : ListDto(items)
    {
        public string Name { get; } = name ?? throw new ArgumentNullException(nameof(name));
    }

    public sealed class TaggedListDto(List<int> items) : ListDto(items)
    {
        public string? Tag { get; set; }
    }

    [MessagePackObject]
    public sealed class OptionalDto(int? value)
    {
        // Rejects what the capped formatter makes of a large value.
        [Key(0)]
        public int? Value { get; } = value == 100 ? 99 : value;
    }

    private sealed class CappedFormatter : IMessagePackFormatter<int>
    {
        public void Serialize(ref MessagePackWriter writer, int value, MessagePackSerializerOptions options) =>
            writer.Write(value);

        public int Deserialize(ref MessagePackReader reader, MessagePackSerializerOptions options) =>
            Math.Min(reader.ReadInt32(), 100);
    }

    [MessagePackObject]
    public class ItemsDto(List<int> items)
    {
        [Key(0)]
        public List<int> Items { get; } = items;
    }

    [MessagePackObject]
    public sealed class ExtraItemsDto(List<int> values, string extra) : ItemsDto(values)
    {
        [Key(1)]
        public string Extra { get; } = extra ?? throw new ArgumentNullException(nameof(extra));
    }

    [MessagePackObject(AllowPrivate = true)]
    public sealed class BagDto(int id)
    {
        [IgnoreMember]
        private int _reads;

        [Key(0)]
        public int Id { get; } = id < 0 ? id - 1 : id;

        [Key(1)]
        public System.Collections.Concurrent.ConcurrentBag<int> Items { get; set; } = [];

        public int CountRead() => ++_reads;
    }

    public abstract class MessageDto
    {
        [Key(0)]
        public abstract string Kind { get; }
    }

    [MessagePackObject]
    public sealed class PingDto : MessageDto
    {
        [Key(0)]
        public override string Kind => "ping";

        [Key(1)]
        public int Count { get; set; }
    }

    [MessagePackObject]
    public sealed class ReportDto
    {
        public ReportDto()
        {
        }

        public ReportDto(int[] values, int total)
        {
            Values = values;
            Total = total;
        }

        [Key(0)]
        public int[] Values { get; } = [];

        [IgnoreMember]
        public int Total { get; }
    }

    [MessagePackObject]
    public sealed class ShortKeyDto(string name)
    {
        [Key("n")]
        public string Name { get; } = name;
    }

    public sealed class SharedCheckDto(int[] values)
    {
        public int[] Values { get; } = values;
    }

    public sealed class DatesDto(DateTime[] at)
    {
        public DateTime[] At { get; } = at.Any(static date => date.Kind == DateTimeKind.Utc)
            ? throw new ArgumentException("UTC is not allowed.", nameof(at))
            : at;
    }

    private sealed class IntFormatter : IMessagePackFormatter<int>
    {
        public void Serialize(ref MessagePackWriter writer, int value, MessagePackSerializerOptions options) =>
            writer.Write(value);

        public int Deserialize(ref MessagePackReader reader, MessagePackSerializerOptions options) => reader.ReadInt32();
    }
}
