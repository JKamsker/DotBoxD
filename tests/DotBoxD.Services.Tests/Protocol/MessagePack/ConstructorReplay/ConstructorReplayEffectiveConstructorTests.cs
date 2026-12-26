using System.Buffers;
using DotBoxD.Codecs.MessagePack;
using MessagePack;
using Xunit;

namespace DotBoxD.Services.Tests.Protocol.MessagePack.ConstructorReplay;

public sealed class ConstructorReplayEffectiveConstructorTests
{
    [Fact]
    public void Attributed_constructor_is_replayed_instead_of_the_longest_match()
    {
        var serializer = new MessagePackRpcSerializer();
        var value = new AttributedDto(5);

        var roundTrip = RoundTrip(serializer, value);

        Assert.Equal(5, roundTrip.Id);
        Assert.Equal(0, AttributedDto.LongConstructorCalls);
    }

    [Fact]
    public void Attributed_constructor_that_changes_values_fails_closed()
    {
        var serializer = new MessagePackRpcSerializer();
        var value = new AttributedChangingDto(5, 6);

        var exception = Assert.Throws<MessagePackSerializationException>(
            () => serializer.Serialize(new ArrayBufferWriter<byte>(), value));

        Assert.Contains("constructor-bound get-only values", exception.Message);
    }

    [Fact]
    public void Integer_keys_bind_constructor_parameters_by_position()
    {
        var serializer = new MessagePackRpcSerializer();
        var value = new PositionalDto(5, 6);

        var roundTrip = RoundTrip(serializer, value);

        Assert.Equal(5, roundTrip.First);
        Assert.Equal(6, roundTrip.Second);
    }

    [Fact]
    public void Integer_keys_that_swap_constructor_arguments_fail_closed()
    {
        var serializer = new MessagePackRpcSerializer();

        Assert.Throws<MessagePackSerializationException>(
            () => serializer.Serialize(new ArrayBufferWriter<byte>(), new SwappedKeysDto(5, 6)));
    }

    [Fact]
    public void Integer_keys_do_not_treat_case_distinct_properties_as_ambiguous()
    {
        var serializer = new MessagePackRpcSerializer();

        var roundTrip = RoundTrip(serializer, new CaseDistinctKeyedDto(5, 6));

        Assert.Equal(5, roundTrip.Id);
        Assert.Equal(6, roundTrip.ID);
    }

    [Fact]
    public void String_keys_bind_constructor_parameters_by_key()
    {
        var serializer = new MessagePackRpcSerializer();

        var roundTrip = RoundTrip(serializer, new StringKeyDto(5));

        Assert.Equal(5, roundTrip.Id);
        Assert.Throws<MessagePackSerializationException>(
            () => serializer.Serialize(new ArrayBufferWriter<byte>(), new StringKeyDto(-5)));
    }

    [Fact]
    public void Data_contract_order_binds_constructor_parameters_by_position()
    {
        var serializer = new MessagePackRpcSerializer();

        var roundTrip = RoundTrip(serializer, new DataContractDto(5, 6));

        Assert.Equal(5, roundTrip.First);
        Assert.Equal(6, roundTrip.Second);
        Assert.Throws<MessagePackSerializationException>(
            () => serializer.Serialize(new ArrayBufferWriter<byte>(), new DataContractDto(-5, 6)));
    }

    [Fact]
    public void Constructor_bound_fields_use_the_formatter_for_validation()
    {
        var serializer = new MessagePackRpcSerializer();

        var roundTrip = RoundTrip(serializer, new FieldBoundDto(5, "name"));

        Assert.Equal(5, roundTrip.Id);
        Assert.Equal("name", roundTrip.Name);
        Assert.Equal(0, FieldBoundDto.ShortConstructorCalls);
        Assert.Throws<MessagePackSerializationException>(
            () => serializer.Serialize(new ArrayBufferWriter<byte>(), new FieldBoundDto(-5, "name")));
    }

    [Fact]
    public void Ignored_property_does_not_select_a_constructor()
    {
        var serializer = new MessagePackRpcSerializer();

        var roundTrip = RoundTrip(serializer, new IgnoredPropertyDto(5));

        Assert.Equal(5, roundTrip.Id);
        Assert.Equal(0, IgnoredPropertyDto.LongConstructorCalls);
    }

    private static T RoundTrip<T>(MessagePackRpcSerializer serializer, T value)
    {
        var writer = new ArrayBufferWriter<byte>();
        serializer.Serialize(writer, value);
        return serializer.Deserialize<T>(writer.WrittenMemory);
    }

    public sealed class AttributedDto
    {
        [SerializationConstructor]
        public AttributedDto(int id) => Id = id;

        public AttributedDto(int id, int doubled)
        {
            LongConstructorCalls++;
            Id = id + doubled;
        }

        public static int LongConstructorCalls { get; private set; }

        public int Id { get; }

        public int Doubled => Id * 2;
    }

    public sealed class AttributedChangingDto
    {
        [SerializationConstructor]
        public AttributedChangingDto(int id) => Id = id + 1;

        public AttributedChangingDto(int id, int extra)
        {
            Id = id;
            Extra = extra;
        }

        public int Id { get; }

        public int Extra { get; }
    }

    [MessagePackObject]
    public sealed class PositionalDto
    {
        public PositionalDto(int second, int first)
        {
            First = second;
            Second = first;
        }

        [Key(0)]
        public int First { get; }

        [Key(1)]
        public int Second { get; }
    }

    [MessagePackObject]
    public sealed class SwappedKeysDto
    {
        public SwappedKeysDto(int first, int second)
        {
            First = first;
            Second = second;
        }

        [Key(1)]
        public int First { get; }

        [Key(0)]
        public int Second { get; }
    }

    [MessagePackObject]
    public sealed class CaseDistinctKeyedDto
    {
        public CaseDistinctKeyedDto(int first, int second)
        {
            Id = first;
            ID = second;
        }

        [Key(0)]
        public int Id { get; }

        [Key(1)]
        public int ID { get; }
    }

    [MessagePackObject]
    public sealed class StringKeyDto
    {
        public StringKeyDto(int identifier) => Id = identifier < 0 ? identifier - 1 : identifier;

        [Key("identifier")]
        public int Id { get; }
    }

    [System.Runtime.Serialization.DataContract]
    public sealed class DataContractDto
    {
        public DataContractDto(int left, int right)
        {
            First = left < 0 ? left - 1 : left;
            Second = right;
        }

        [System.Runtime.Serialization.DataMember(Order = 1)]
        public int First { get; }

        [System.Runtime.Serialization.DataMember(Order = 2)]
        public int Second { get; }

        public int NotSerialized => First + Second;
    }

    public sealed class FieldBoundDto
    {
#pragma warning disable CA1051 // The public field is the shape under test.
        public readonly int Id;
#pragma warning restore CA1051

        public FieldBoundDto(int id, string name)
        {
            Id = id < 0 ? id - 1 : id;
            Name = name;
        }

        public FieldBoundDto(string name)
        {
            ShortConstructorCalls++;
            Name = name;
        }

        public static int ShortConstructorCalls { get; private set; }

        public string Name { get; }
    }

    public sealed class IgnoredPropertyDto
    {
        public IgnoredPropertyDto(int id) => Id = id;

        public IgnoredPropertyDto(int id, int ignored)
        {
            LongConstructorCalls++;
            Id = id;
            Ignored = ignored;
        }

        public static int LongConstructorCalls { get; private set; }

        public int Id { get; }

        [IgnoreMember]
        public int Ignored { get; }
    }
}
