using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using DotBoxD.Codecs.MessagePack;
using MessagePack;
using MessagePack.Resolvers;

namespace DotBoxD.AotSmoke;

public static class AotConstructorReplaySmoke
{
    // Cross the runtime's hot-validator admission threshold. NativeAOT must keep using the
    // reflection path because dynamic code compilation is unavailable there.
    private const int ReplayCount = 8193;

    // The source-generated formatters infer the constructor, so replay applies to them. They do
    // not themselves promise reflection metadata. Root this smoke's public replay shape explicitly so
    // NativeAOT exercises the reflective validator rather than trimming the constructor/properties.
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
        var serializer = MessagePackRpcSerializer.CreateWithResolver(
            CompositeResolver.Create(GeneratedMessagePackResolver.Instance, BuiltinResolver.Instance));
        var value = new ReplayDerivedDto(42, changesValue: false);
        ReplayBaseDto asBase = value;
        var writer = new ArrayBufferWriter<byte>();
        for (var i = 0; i < ReplayCount; i++)
        {
            serializer.Serialize(writer, asBase);
            writer.Clear();
            serializer.Serialize(writer, value);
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
            initialBytes) &&
            FailsWithoutWriting(serializer, writer, new ReplayCollectionDto([]), initialBytes);
        return exactRoundTrip.Id == value.Id && changingValueFailed && RunFormatterReplay(serializer);
    }

    // A collection needs the formatter round trip, and a union asks for the formatter of the runtime type.
    // Neither may depend on code that only a JIT can create, however often the value is sent.
    [DynamicDependency(
        DynamicallyAccessedMemberTypes.PublicConstructors |
        DynamicallyAccessedMemberTypes.PublicProperties,
        typeof(ReplayCollectionDto))]
    private static bool RunFormatterReplay(MessagePackRpcSerializer serializer)
    {
        var value = new ReplayCollectionDto([1, 2, 3]);
        IReplayContract asUnion = value;
        var writer = new ArrayBufferWriter<byte>();
        for (var i = 0; i < ReplayCount; i++)
        {
            writer.Clear();
            serializer.Serialize(writer, value);
            writer.Clear();
            serializer.Serialize(writer, asUnion);
        }

        return serializer.Deserialize<IReplayContract>(writer.WrittenMemory) is ReplayCollectionDto { Values.Length: 3 };
    }

    private static bool FailsWithoutWriting<T>(
        MessagePackRpcSerializer serializer,
        ArrayBufferWriter<byte> writer,
        T value,
        byte[] initialBytes)
    {
        try
        {
            serializer.Serialize(writer, value);
            return false;
        }
        catch (MessagePackSerializationException exception)
        {
            return exception.Message.Contains(typeof(T).Name, StringComparison.Ordinal) &&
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

    [Union(0, typeof(ReplayCollectionDto))]
    public interface IReplayContract;

    [MessagePackObject]
    public sealed class ReplayCollectionDto(int[] values) : IReplayContract
    {
        [Key(0)]
        // An empty array never settles, so sending one has to fail.
        public int[] Values { get; } = values.Length < 3 ? [.. values, 0] : values;
    }
}
