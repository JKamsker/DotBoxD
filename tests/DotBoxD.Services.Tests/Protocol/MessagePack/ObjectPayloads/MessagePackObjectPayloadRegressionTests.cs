using DotBoxD.Codecs.MessagePack;
using DotBoxD.Services.Serialization;
using MessagePack;
using Xunit;

namespace DotBoxD.Services.Tests.Protocol.MessagePack;

public sealed class MessagePackObjectPayloadRegressionTests
{
    [Theory]
    [MemberData(nameof(PrimitiveObjectPayloads))]
    public void Primitive_object_payloads_round_trip_exact_shape(object value)
    {
        var serializer = new MessagePackRpcSerializer();

        // The selected primitive values must preserve exact CLR runtime type through
        // MessagePack's primitive object formatter, not just value equality.
        using var payload = serializer.SerializeToPayload<object?>(value);
        var roundTrip = serializer.Deserialize<object?>(payload.Memory);

        Assert.NotNull(roundTrip);
        Assert.Equal(value.GetType(), roundTrip.GetType());
        Assert.Equal(value, roundTrip);
    }

    [Theory]
    [MemberData(nameof(EnumAndAggregateObjectPayloads))]
    public void Object_declared_enum_and_aggregate_payloads_fail_closed(
        ObjectPayloadCase scenario)
    {
        var serializer = new MessagePackRpcSerializer();

        Assert.Throws<MessagePackSerializationException>(() =>
        {
            using var payload = serializer.SerializeToPayload<object?>(scenario.Value);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Inbound_object_declared_containers_are_rejected_before_they_are_materialized(bool map)
    {
        // A remote peer controls this payload. Rejecting from the header means a large container is
        // never decoded into boxed elements just to be refused by the scalar type check afterwards.
        const int Elements = 20_000;
        var buffer = new System.Buffers.ArrayBufferWriter<byte>();
        var writer = new MessagePackWriter(buffer);
        if (map)
        {
            writer.WriteMapHeader(Elements);
        }
        else
        {
            writer.WriteArrayHeader(Elements);
        }

        for (var i = 0; i < Elements; i++)
        {
            writer.Write(i);
            if (map)
            {
                writer.Write(i);
            }
        }

        writer.Flush();
        var serializer = new MessagePackRpcSerializer();
        var bytes = buffer.WrittenMemory;
        _ = Assert.Throws<MessagePackSerializationException>(() => serializer.Deserialize<object?>(bytes));

        var before = GC.GetAllocatedBytesForCurrentThread();
        var error = Assert.Throws<MessagePackSerializationException>(() => serializer.Deserialize<object?>(bytes));
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Contains("primitive scalar", error.ToString(), StringComparison.Ordinal);
        Assert.True(allocated < 64 * 1024, $"Rejecting the container allocated {allocated} bytes.");
    }

    public static TheoryData<object> PrimitiveObjectPayloads()
        => new()
        {
            // Avoid MessagePack fixint-overlap values, such as small positive short/int cases,
            // when adding values here. The cases are intentionally chosen to keep wire-format
            // type fidelity stable under MessagePackRpcSerializer's current object behavior.
            "player-one",
            (byte)42,
            (sbyte)-7,
            (short)-1234,
            (ushort)1234,
            123456789,
            123456789U,
            9876543210L,
            9876543210UL,
            12.5F,
            12.5D,
            true,
        };

    public static TheoryData<ObjectPayloadCase> EnumAndAggregateObjectPayloads()
        => new()
        {
            new ObjectPayloadCase("enum", ProbeEnum.Beta),
            new ObjectPayloadCase("flags enum", ProbeFlags.A | ProbeFlags.High),
            new ObjectPayloadCase("tuple", (1, 2)),
            new ObjectPayloadCase("string array", new[] { "left", "right" }),
            new ObjectPayloadCase(
                "dictionary",
                new Dictionary<string, int> { ["left"] = 1, ["right"] = 2 }),
        };

    public sealed record ObjectPayloadCase(
        string Name,
        object Value)
    {
        public override string ToString() => Name;
    }

    private enum ProbeEnum
    {
        Alpha = 1,
        Beta = 2,
    }

    [Flags]
    private enum ProbeFlags : ulong
    {
        A = 1,
        High = 1UL << 63,
    }
}
