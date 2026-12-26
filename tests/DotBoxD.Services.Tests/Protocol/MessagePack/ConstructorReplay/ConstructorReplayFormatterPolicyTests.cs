using System.Buffers;
using DotBoxD.Codecs.MessagePack;
using MessagePack;
using MessagePack.Formatters;
using MessagePack.Resolvers;
using Xunit;

namespace DotBoxD.Services.Tests.Protocol.MessagePack.ConstructorReplay;

public sealed class ConstructorReplayFormatterPolicyTests
{
    [Fact]
    public void Resolver_supplied_formatter_owns_construction()
    {
        var serializer = MessagePackRpcSerializer.CreateWithResolver(
            CompositeResolver.Create(new FactoryFormatter()));

        var roundTrip = RoundTrip(serializer, FactoryDto.Create(5));

        Assert.Equal(6, roundTrip.Id);
        Assert.Equal(2, FactoryDto.ConstructorCalls);
    }

    [Fact]
    public void Attributed_formatter_owns_construction()
    {
        var roundTrip = RoundTrip(new MessagePackRpcSerializer(), new AttributedFormatterDto(5));

        Assert.Equal(6, roundTrip.Id);
    }

    [Fact]
    public void Same_type_is_validated_per_serializer_options()
    {
        var custom = MessagePackRpcSerializer.CreateWithResolver(
            CompositeResolver.Create(new PerOptionsFormatter()));
        var inferred = new MessagePackRpcSerializer();
        var value = new PerOptionsDto(5);

        Assert.Equal(6, RoundTrip(custom, value).Id);
        Assert.Throws<MessagePackSerializationException>(
            () => inferred.Serialize(new ArrayBufferWriter<byte>(), value));
        Assert.Equal(6, RoundTrip(custom, value).Id);
    }

    [Fact]
    public void Union_member_formatter_owns_construction()
    {
        IUnionContract value = new UnionFormatterDto(5);

        Assert.Equal(6, RoundTrip(new MessagePackRpcSerializer(), value).Id);
    }

    [Fact]
    public void Union_member_with_inferred_constructor_still_fails_closed()
    {
        IUnionContract value = new UnionInferredDto(5);

        Assert.Throws<MessagePackSerializationException>(
            () => new MessagePackRpcSerializer().Serialize(new ArrayBufferWriter<byte>(), value));
    }

    [Fact]
    public void Union_member_with_collection_round_trips()
    {
        ICollectionContract value = new UnionCollectionDto([1, 2, 3]);

        Assert.Equal([1, 2, 3], RoundTrip(new MessagePackRpcSerializer(), value).Values);
    }

    [Fact]
    public void Union_member_with_changing_collection_fails_closed()
    {
        ICollectionContract value = new UnionChangingCollectionDto([1, 2, 3]);

        Assert.Throws<MessagePackSerializationException>(
            () => new MessagePackRpcSerializer().Serialize(new ArrayBufferWriter<byte>(), value));
    }

    [Fact]
    public void Built_in_version_formatter_is_not_replayed()
    {
        var value = new Version(1, 2);

        Assert.Equal(value, RoundTrip(new MessagePackRpcSerializer(), value));
    }

    private static T RoundTrip<T>(MessagePackRpcSerializer serializer, T value)
    {
        var writer = new ArrayBufferWriter<byte>();
        serializer.Serialize(writer, value);
        return serializer.Deserialize<T>(writer.WrittenMemory);
    }

    public sealed class FactoryDto
    {
        public FactoryDto(int id)
        {
            ConstructorCalls++;
            Id = id + 1;
        }

        public static int ConstructorCalls { get; private set; }

        public int Id { get; }

        public static FactoryDto Create(int id) => new(id);
    }

    private sealed class FactoryFormatter : UndoingFormatter<FactoryDto>
    {
        protected override int GetId(FactoryDto value) => value.Id;

        protected override FactoryDto Create(int id) => FactoryDto.Create(id);
    }

    [MessagePackFormatter(typeof(AttributedFormatter))]
    public sealed class AttributedFormatterDto(int id)
    {
        public int Id { get; } = id + 1;
    }

    public sealed class AttributedFormatter : UndoingFormatter<AttributedFormatterDto>
    {
        protected override int GetId(AttributedFormatterDto value) => value.Id;

        protected override AttributedFormatterDto Create(int id) => new(id);
    }

    public sealed class PerOptionsDto(int id)
    {
        public int Id { get; } = id + 1;
    }

    private sealed class PerOptionsFormatter : UndoingFormatter<PerOptionsDto>
    {
        protected override int GetId(PerOptionsDto value) => value.Id;

        protected override PerOptionsDto Create(int id) => new(id);
    }

    [Union(0, typeof(UnionFormatterDto))]
    [Union(1, typeof(UnionInferredDto))]
    public interface IUnionContract
    {
        int Id { get; }
    }

    [MessagePackFormatter(typeof(UnionMemberFormatter))]
    public sealed class UnionFormatterDto(int id) : IUnionContract
    {
        public int Id { get; } = id + 1;
    }

    public sealed class UnionMemberFormatter : UndoingFormatter<UnionFormatterDto>
    {
        protected override int GetId(UnionFormatterDto value) => value.Id;

        protected override UnionFormatterDto Create(int id) => new(id);
    }

    [MessagePackObject]
    public sealed class UnionInferredDto(int id) : IUnionContract
    {
        [Key(0)]
        public int Id { get; } = id + 1;
    }

    [Union(0, typeof(UnionCollectionDto))]
    [Union(1, typeof(UnionChangingCollectionDto))]
    public interface ICollectionContract
    {
        int[] Values { get; }
    }

    [MessagePackObject]
    public sealed class UnionCollectionDto(int[] values) : ICollectionContract
    {
        [Key(0)]
        public int[] Values { get; } = values;
    }

    [MessagePackObject]
    public sealed class UnionChangingCollectionDto(int[] values) : ICollectionContract
    {
        [Key(0)]
        public int[] Values { get; } = [.. values, 1];
    }

    public abstract class UndoingFormatter<T> : IMessagePackFormatter<T>
    {
        public void Serialize(ref MessagePackWriter writer, T value, MessagePackSerializerOptions options) =>
            writer.Write(GetId(value) - 1);

        public T Deserialize(ref MessagePackReader reader, MessagePackSerializerOptions options) =>
            Create(reader.ReadInt32());

        protected abstract int GetId(T value);

        protected abstract T Create(int id);
    }
}
