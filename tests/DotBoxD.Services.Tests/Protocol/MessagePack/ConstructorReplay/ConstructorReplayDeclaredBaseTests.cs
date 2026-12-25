using System.Buffers;
using DotBoxD.Codecs.MessagePack;
using MessagePack;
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
        Assert.Equal("fixed", RoundTrip<TitledListDto>(new FixedTitleListDto([1, 2])).Title);
        Assert.Equal("fixed", RoundTrip<MapBaseDto>(new FixedMapDto([1, 2])).Kind);
    }

    [Fact]
    public void Subclass_without_a_formatter_is_checked_as_its_base()
    {
        Assert.Equal([1, 2], RoundTrip<ListDto>(new HiddenListDto([1, 2])).Items);
        Assert.Throws<MessagePackSerializationException>(
            () => _serializer.Serialize<ListDto>(new ArrayBufferWriter<byte>(), new HiddenListDto([])));
    }

    [Fact]
    public void Keyed_subclass_that_changes_its_argument_is_checked_as_its_base() =>
        Assert.Equal("late.", RoundTrip<FailureDto>(new DottedDto("late", 1)).Message);

    [Fact]
    public void Constructor_that_takes_a_nullable_for_a_plain_value_is_not_predicted() =>
        Assert.Null(ConstructorReplayShape.TryCreate(typeof(OptionalCountDto))!.Constructor);

    [Fact]
    public void Reordered_settable_collection_does_not_reject_an_unchanged_get_only_list()
    {
        var value = new ReportWithBagDto([1, 2]);
        value.Items.Add(1);
        value.Items.Add(2);

        Assert.Equal([1, 2], RoundTrip(value).Rows);
        Assert.Throws<MessagePackSerializationException>(
            () => _serializer.Serialize(new ArrayBufferWriter<byte>(), new ReportWithBagDto([-1]) { Items = value.Items }));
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
    public void Override_of_a_redeclared_property_is_not_predicted() =>
        Assert.Null(ConstructorReplayShape.TryCreate(typeof(RedeclaredDto))!.Constructor);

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

    private T RoundTrip<T>(T value)
    {
        var writer = new ArrayBufferWriter<byte>();
        _serializer.Serialize(writer, value);
        return _serializer.Deserialize<T>(writer.WrittenMemory);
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
        // An empty list never settles, so sending one has to fail.
        public List<int> Items { get; } = items.Count < 2 ? [.. items, 0] : items;
    }

    internal sealed class HiddenListDto(List<int> items) : ListDto(items);

    public sealed class DottedDto(string message, int code) : FailureDto(message + ".", code);

    public sealed class OptionalCountDto(int? count)
    {
        public int Count { get; } = count ?? 0;
    }

    [MessagePackObject(true)]
    public class MapBaseDto(string kind, int[] items)
    {
        public string Kind { get; } = kind;

        public int[] Items { get; } = items;
    }

    public sealed class FixedMapDto(int[] items) : MapBaseDto("fixed", items);

    [MessagePackObject]
    public sealed class ReportWithBagDto(List<int> source)
    {
        [Key(0)]
        public List<int> Rows { get; } = source[0] < 0 ? [source[0] - 1] : source;

        [Key(1)]
        public System.Collections.Concurrent.ConcurrentBag<int> Items { get; set; } = [];
    }

    public sealed class NamedListDto(List<int> items, string name) : ListDto(items)
    {
        public string Name { get; } = name ?? throw new ArgumentNullException(nameof(name));
    }

    public sealed class TaggedListDto(List<int> items) : ListDto(items)
    {
        public string? Tag { get; set; }
    }

    public class TitledListDto(List<int> items, string title)
    {
        public List<int> Items { get; } = items;

        public string Title { get; } = title;
    }

    public sealed class FixedTitleListDto(List<int> items) : TitledListDto(items, "fixed");

    public class FirstSlotDto
    {
        public virtual int Id => 1;
    }

    public class SecondSlotDto : FirstSlotDto
    {
        public new virtual int Id => 2;
    }

    public sealed class RedeclaredDto(int id) : SecondSlotDto
    {
        public override int Id { get; } = id;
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
}
