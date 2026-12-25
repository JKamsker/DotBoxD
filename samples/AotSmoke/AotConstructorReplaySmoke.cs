using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using DotBoxD.Codecs.MessagePack;
using MessagePack;

namespace DotBoxD.AotSmoke;

public static class AotConstructorReplaySmoke
{
    // Cross the runtime's hot-validator admission threshold. NativeAOT must keep using the
    // reflection path because dynamic code compilation is unavailable there.
    private const int ReplayCount = 8193;

    // The source-generated formatters infer the constructor, so replay applies to them. They do not
    // themselves promise reflection metadata. Root this smoke's
    // public replay shape explicitly so NativeAOT exercises the reflective validator rather than
    // trimming the constructor/properties and bypassing the guard as an unsupported shape.
    [DynamicDependency(
        DynamicallyAccessedMemberTypes.PublicConstructors |
        DynamicallyAccessedMemberTypes.PublicProperties,
        typeof(ReplayBaseDto))]
    [DynamicDependency(
        DynamicallyAccessedMemberTypes.PublicConstructors |
        DynamicallyAccessedMemberTypes.PublicProperties,
        typeof(ReplayDerivedDto))]
    public static bool Run()
    {
        var serializer = MessagePackRpcSerializer.CreateWithResolver(GeneratedMessagePackResolver.Instance);
        var value = new ReplayDerivedDto(42, changesValue: false);
        ReplayBaseDto asBase = value;
        var writer = new ArrayBufferWriter<byte>();
        for (var i = 0; i < ReplayCount; i++)
        {
            serializer.Serialize(writer, asBase);
            writer.Clear();
        }

        serializer.Serialize(writer, value);
        var exactRoundTrip = serializer.Deserialize<ReplayDerivedDto>(writer.WrittenMemory);
        writer.Clear();
        writer.Write(new byte[] { 0x91, 0x2a });
        var initialBytes = writer.WrittenSpan.ToArray();
        var changingValueFailed = FailsWithoutWriting(
            serializer,
            writer,
            new ReplayDerivedDto(42, changesValue: true),
            initialBytes);
        return exactRoundTrip.Id == value.Id && changingValueFailed;
    }

    private static bool FailsWithoutWriting(
        MessagePackRpcSerializer serializer,
        ArrayBufferWriter<byte> writer,
        ReplayDerivedDto value,
        byte[] initialBytes)
    {
        try
        {
            serializer.Serialize(writer, value);
            return false;
        }
        catch (MessagePackSerializationException exception)
        {
            return exception.Message.Contains(nameof(ReplayDerivedDto), StringComparison.Ordinal) &&
                writer.WrittenSpan.SequenceEqual(initialBytes);
        }
    }

    [MessagePackObject]
    public class ReplayBaseDto
    {
        public ReplayBaseDto(int id, bool changesValue)
        {
            Id = id;
            ChangesValue = changesValue;
        }

        [Key(0)]
        public int Id { get; }

        [Key(1)]
        public bool ChangesValue { get; }
    }

    [MessagePackObject]
    public sealed class ReplayDerivedDto : ReplayBaseDto
    {
        public ReplayDerivedDto(int id, bool changesValue)
            : base(changesValue ? id + 1 : id, changesValue)
        {
        }
    }
}
