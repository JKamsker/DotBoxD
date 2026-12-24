using System.Buffers;
using DotBoxD.Codecs.MessagePack;
using DotBoxD.Services.Protocol;
using MessagePack;
using Xunit;

namespace DotBoxD.Services.Tests.Protocol.EnvelopeValidation;

/// <summary>The error for a refused request names the field and the reason the remote side has to fix.</summary>
public sealed class RpcRequestFieldErrorTests
{
    [Theory]
    [InlineData("ServiceName")]
    [InlineData("MethodName")]
    public void Too_long_name_is_reported_for_its_own_field(string field)
    {
        var error = DeserializeFailure((ref MessagePackWriter message) =>
        {
            message.WriteMapHeader(1);
            message.Write(field);
            message.Write(new string('a', 1025));
        });

        Assert.Equal($"RPC request {field} is longer than 1024 UTF-8 bytes.", error);
    }

    [Theory]
    [InlineData("ServiceName", "MethodName")]
    [InlineData("MethodName", "ServiceName")]
    public void Omitted_name_is_reported_as_missing(string omitted, string present)
    {
        var error = DeserializeFailure((ref MessagePackWriter message) =>
        {
            message.WriteMapHeader(2);
            message.Write("MessageId");
            message.Write(1);
            message.Write(present);
            message.Write("name");
        });

        Assert.Equal($"RPC request is missing required {omitted}.", error);
    }

    [Fact]
    public void Stream_count_is_checked_against_the_remaining_bytes_and_not_the_consumed_ones()
    {
        // The bytes before the array could hold one handle, but the one byte after its header cannot.
        var error = DeserializeFailure((ref MessagePackWriter message) =>
        {
            message.WriteMapHeader(2);
            message.Write("ServiceName");
            message.Write(new string('a', 100));
            message.Write("Streams");
            message.WriteArrayHeader(1);
            message.WriteNil();
        });

        Assert.Equal("RPC request stream handle count exceeds the remaining payload.", error);
    }

    private delegate void WriteEnvelope(ref MessagePackWriter message);

    private static string DeserializeFailure(WriteEnvelope write)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var message = new MessagePackWriter(buffer);
        write(ref message);
        message.Flush();

        return Assert.Throws<MessagePackSerializationException>(
            () => new MessagePackRpcSerializer().Deserialize<RpcRequest>(buffer.WrittenMemory)).Message;
    }
}
