using System.Buffers;
using DotBoxD.Codecs.MessagePack;
using MessagePack;
using MessagePack.Formatters;
using MessagePack.Resolvers;
using Xunit;

namespace DotBoxD.Services.Tests.Protocol.MessagePack.ConstructorReplay;

/// <summary>The direct check may only replace a round trip that hands the constructor the same values.</summary>
public sealed class ConstructorReplayArgumentFormatterTests
{
    private readonly MessagePackRpcSerializer _serializer = new();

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
        Assert.True(ConstructorReplayTestSupport.HasDirectCheck<DatesDto>());

        Assert.Throws<MessagePackSerializationException>(() => serializer.Serialize(
            new ArrayBufferWriter<byte>(),
            new DatesDto([new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Unspecified)])));
    }

    [Fact]
    public void Serializer_with_a_custom_element_formatter_keeps_the_round_trip()
    {
        Send(_serializer, new CappedListDto([1]), SerializedConstructorReplay.CompilationThreshold);
        Assert.True(ConstructorReplayTestSupport.HasDirectCheck<CappedListDto>());
        var custom = MessagePackRpcSerializer.CreateWithResolver(CompositeResolver.Create(new CappedFormatter()));

        custom.Serialize(new ArrayBufferWriter<byte>(), new CappedListDto([1]));
        Assert.Throws<MessagePackSerializationException>(
            () => custom.Serialize(new ArrayBufferWriter<byte>(), new CappedListDto([200])));
    }

    private static void Send<T>(MessagePackRpcSerializer serializer, T value, int count)
    {
        for (var i = 0; i < count; i++)
        {
            serializer.Serialize(new ArrayBufferWriter<byte>(), value);
        }
    }

    [MessagePackObject]
    public sealed class OptionalDto(int? value)
    {
        // Rejects what the capped formatter makes of a large value.
        [Key(0)]
        public int? Value { get; } = value == 100 ? 99 : value;
    }

    public sealed class CappedListDto(IReadOnlyList<int> values)
    {
        // MessagePack writes List<int> without the element formatter, but not this interface.
        public IReadOnlyList<int> Values { get; } = values.Contains(100) ? [99] : values;
    }

    private sealed class CappedFormatter : IMessagePackFormatter<int>
    {
        public void Serialize(ref MessagePackWriter writer, int value, MessagePackSerializerOptions options) =>
            writer.Write(value);

        public int Deserialize(ref MessagePackReader reader, MessagePackSerializerOptions options) =>
            Math.Min(reader.ReadInt32(), 100);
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
