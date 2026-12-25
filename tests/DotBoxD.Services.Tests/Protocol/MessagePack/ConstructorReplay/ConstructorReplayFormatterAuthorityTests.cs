using System.Buffers;
using DotBoxD.Codecs.MessagePack;
using MessagePack;
using MessagePack.Formatters;
using MessagePack.Resolvers;
using Xunit;

namespace DotBoxD.Services.Tests.Protocol.MessagePack.ConstructorReplay;

/// <summary>Shapes where only the effective formatter knows how a value is rebuilt.</summary>
public sealed class ConstructorReplayFormatterAuthorityTests
{
    [Fact]
    public void Field_and_property_that_differ_by_case_round_trip() =>
        Assert.Equal(5, RoundTrip(new MessagePackRpcSerializer(), new FieldAccessorDto(5)).Id);

    [Fact]
    public void Private_base_member_keeps_its_position()
    {
        var value = RoundTrip(new MessagePackRpcSerializer(), new PrivateBaseDerivedDto("i", "n") { Title = "t" });

        Assert.Equal("i", value.ReadId());
        Assert.Equal("n", value.Name);
    }

    [Fact]
    public void Private_member_of_an_allow_private_resolver_keeps_its_position()
    {
        var serializer = MessagePackRpcSerializer.CreateWithResolver(StandardResolverAllowPrivate.Instance);

        Assert.Equal("n", RoundTrip(serializer, new PrivateFieldDto("i", "n") { Title = "t" }).Name);
    }

    [Fact]
    public void Hidden_property_that_changes_fails_closed() =>
        AssertFailsClosed(new MessagePackRpcSerializer(), new HidingDto("x"));

    [Fact]
    public void Private_constructor_of_an_allow_private_resolver_is_replayed()
    {
        var value = new PrivateConstructorDto([1]);
        Warm(new MessagePackRpcSerializer(), value);

        AssertFailsClosed(
            MessagePackRpcSerializer.CreateWithResolver(ContractlessStandardResolverAllowPrivate.Instance),
            value);
    }

    [Fact]
    public void Lossy_member_formatter_is_not_hidden_by_a_warm_direct_check()
    {
        var custom = MessagePackRpcSerializer.CreateWithResolver(CompositeResolver.Create(new EmptyIsNilFormatter()));
        Warm(new MessagePackRpcSerializer(), new NamedDto([1], "a"));
        Warm(custom, new NamedDto([1], "a"));

        AssertFailsClosed(custom, new NamedDto([1], ""));
    }

    [Fact]
    public void Failing_member_leaves_the_writer_unchanged_after_warmup()
    {
        var serializer = new MessagePackRpcSerializer();
        Warm(serializer, new AtomicDto([1], "a"));
        Assert.True(ConstructorReplayTestSupport.HasDirectCheck<AtomicDto>());
        var writer = new ArrayBufferWriter<byte>();

        Assert.Throws<MessagePackSerializationException>(
            () => serializer.Serialize(writer, new AtomicDto([.. Enumerable.Range(0, 5000)], "\ud800")));

        Assert.Equal(0, writer.WrittenCount);
    }

    [Fact]
    public void Typeless_anonymous_collection_can_be_sent()
    {
        var serializer = new MessagePackRpcSerializer(
            MessagePackSerializerOptions.Standard.WithResolver(TypelessContractlessStandardResolver.Instance));
        var writer = new ArrayBufferWriter<byte>();

        serializer.Serialize<object>(writer, new { A = 1, Items = new[] { 1, 2 } });

        Assert.NotEqual(0, writer.WrittenCount);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Object_declared_values_use_the_runtime_formatter(bool typeless)
    {
        var resolver = typeless
            ? TypelessContractlessStandardResolver.Instance
            : (IFormatterResolver)ContractlessStandardResolver.Instance;
        var serializer = new MessagePackRpcSerializer(MessagePackSerializerOptions.Standard.WithResolver(resolver));

        serializer.Serialize<object>(new ArrayBufferWriter<byte>(), new ScalarDto(5));
        serializer.Serialize<object>(new ArrayBufferWriter<byte>(), new NamedDto([1], "a"));
        AssertFailsClosed<object>(serializer, new ScalarDto(-5));
        AssertFailsClosed<object>(serializer, new AppendingDto([1]));
    }

    [Fact]
    public void Resolver_failures_stay_wrapped()
    {
        var serializer = new MessagePackRpcSerializer(
            MessagePackSerializerOptions.Standard.WithResolver(new ThrowingResolver()));

        Assert.Throws<MessagePackSerializationException>(
            () => serializer.Serialize(new ArrayBufferWriter<byte>(), new ScalarDto(5)));
    }

    [Fact]
    public void Alternating_serializers_do_not_allocate_per_message()
    {
        var first = new MessagePackRpcSerializer();
        var second = new MessagePackRpcSerializer();
        var value = new AlternatingDto(5);
        _ = ConstructorReplayTestSupport.Warm(first, value);
        var writer = ConstructorReplayTestSupport.Warm(second, value);

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < ConstructorReplayTestSupport.AllocationIterations; i++)
        {
            first.Serialize(writer, value);
            writer.Clear();
            second.Serialize(writer, value);
            writer.Clear();
        }

        Assert.InRange(
            GC.GetAllocatedBytesForCurrentThread() - before,
            0,
            64L * ConstructorReplayTestSupport.AllocationIterations);
    }

    private static T RoundTrip<T>(MessagePackRpcSerializer serializer, T value)
    {
        var writer = new ArrayBufferWriter<byte>();
        serializer.Serialize(writer, value);
        return serializer.Deserialize<T>(writer.WrittenMemory);
    }

    private static void AssertFailsClosed<T>(MessagePackRpcSerializer serializer, T value)
    {
        var writer = new ArrayBufferWriter<byte>();
        var exception = Assert.Throws<MessagePackSerializationException>(() => serializer.Serialize(writer, value));
        Assert.Contains("constructor-bound get-only values", exception.Message);
        Assert.Equal(0, writer.WrittenCount);
    }

    private static void Warm<T>(MessagePackRpcSerializer serializer, T value)
    {
        for (var i = 0; i < SerializedConstructorReplay.CompilationThreshold; i++)
        {
            serializer.Serialize(new ArrayBufferWriter<byte>(), value);
        }
    }

#pragma warning disable CA1051, IDE1006, SA1307 // The public lowercase field is the shape under test.
    public sealed class FieldAccessorDto
    {
        public readonly int id;

        public FieldAccessorDto(int id) => this.id = id;

        public int Id => id;
    }
#pragma warning restore CA1051, IDE1006, SA1307

    public class PrivateBaseDto(string id)
    {
        [Key(0)]
        private readonly string _id = id;

        public string ReadId() => _id;
    }

    [MessagePackObject(AllowPrivate = true)]
    public sealed class PrivateBaseDerivedDto(string id, string name) : PrivateBaseDto(id)
    {
        [Key(1)]
        public string Name { get; } = name;

        [Key(2)]
        public string? Title { get; set; }
    }

    [MessagePackObject]
    public sealed class PrivateFieldDto
    {
        [Key(0)]
        private readonly string _id;

        public PrivateFieldDto(string id, string name)
        {
            _id = id;
            Name = name;
        }

        [Key(1)]
        public string Name { get; }

        [Key(2)]
        public string? Title { get; set; }

        public string ReadId() => _id;
    }

    public class HiddenBaseDto(string value)
    {
        public string Value { get; } = value;
    }

    public sealed class HidingDto(string value) : HiddenBaseDto(value + "!")
    {
        public new object Value => base.Value;
    }

    public sealed class PrivateConstructorDto
    {
        public PrivateConstructorDto(int[] values) => Values = values;

        private PrivateConstructorDto(int[] values, int length) => Values = [.. values, length];

        public int[] Values { get; }

        public int Length => Values.Length;
    }

    public sealed class NamedDto(int[] values, string? name)
    {
        public int[] Values { get; } = values;

        public string Name { get; } = name ?? "none";
    }

    public sealed class AtomicDto(int[] values, string name)
    {
        public int[] Values { get; } = values;

        public string Name { get; } = name;
    }

    public sealed class AppendingDto(int[] values)
    {
        public int[] Values { get; } = [.. values, 1];
    }

    public sealed class ScalarDto(int id)
    {
        public int Id { get; } = id < 0 ? id - 1 : id;
    }

    public sealed class AlternatingDto(int id)
    {
        public int Id { get; } = id;
    }

    private sealed class EmptyIsNilFormatter : IMessagePackFormatter<string?>
    {
        public void Serialize(ref MessagePackWriter writer, string? value, MessagePackSerializerOptions options) =>
            writer.Write(string.IsNullOrEmpty(value) ? null : value);

        public string? Deserialize(ref MessagePackReader reader, MessagePackSerializerOptions options) =>
            reader.ReadString();
    }

    private sealed class ThrowingResolver : IFormatterResolver
    {
        public IMessagePackFormatter<T>? GetFormatter<T>() => throw new KeyNotFoundException();
    }
}
