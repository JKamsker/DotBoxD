using System.Buffers;
using DotBoxD.Codecs.MessagePack;
using MessagePack;
using Xunit;

namespace DotBoxD.Services.Tests.Protocol;

public sealed class MessagePackCollectibleOptionsTests
{
    [Fact]
    public void Collectible_options_serialize_scalars_and_refuse_types_without_a_supplied_formatter()
    {
        var serializer = new MessagePackRpcSerializer(MessagePackRpcSerializer.CreateCollectibleOptions());
        var buffer = new ArrayBufferWriter<byte>();
        serializer.Serialize(buffer, 42);
        Assert.Equal(42, serializer.Deserialize<int>(buffer.WrittenMemory));

        var error = Assert.Throws<MessagePackSerializationException>(
            () => serializer.Serialize(new ArrayBufferWriter<byte>(), new UnregisteredDto()));

        Assert.IsType<FormatterNotRegisteredException>(error.InnerException);
    }

    public sealed class UnregisteredDto
    {
        public int Value { get; set; }
    }
}
