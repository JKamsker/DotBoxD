using System.Buffers;
using MessagePack;

namespace DotBoxD.Codecs.MessagePack;

/// <summary>
/// Validates a DTO by comparing its wire bytes before and after a formatter round trip. Hot DTOs whose
/// members can all be copied and compared directly skip the round trip once a compiled check accepts them.
/// </summary>
internal sealed class SerializedConstructorReplay(Type type, ConstructorReplayShape shape)
{
    // A round trip costs several times more than reflective replay, so compiling pays off much earlier.
    internal const int CompilationThreshold = 1024;

    private Func<object, bool>? _directCheck;
    private int _successfulReplays;
    private int _creationState;

    internal bool HasDirectCheck => Volatile.Read(ref _directCheck) is not null;

    /// <summary>Returns false when the value is valid but still has to be written by the caller.</summary>
    public bool TrySerialize<T>(
        IBufferWriter<byte> writer,
        T value,
        MessagePackSerializerOptions options,
        bool dispatchesToRuntimeType)
    {
        // A base-declared value only writes the base members, which the direct check does not model.
        var writesRuntimeType = dispatchesToRuntimeType || typeof(T) == type;
        if (writesRuntimeType && PassesDirectCheck(value!))
        {
            return false;
        }

        var serialized = new ArrayBufferWriter<byte>();
        MessagePackSerializer.Serialize(serialized, value, options);
        var replayedSerialized = new ArrayBufferWriter<byte>();
        Replay<T>(serialized.WrittenMemory, replayedSerialized, options, dispatchesToRuntimeType);
        var written = serialized.WrittenSpan;
        if (!written.SequenceEqual(replayedSerialized.WrittenSpan))
        {
            ConstructorReplayGuard.ThrowChangingValues(type);
        }

        writer.Write(written);
        if (writesRuntimeType)
        {
            CountSuccessfulReplay();
        }

        return true;
    }

    // The round trip stays authoritative: the direct check only proves that nothing changed.
    private bool PassesDirectCheck(object value)
    {
        var directCheck = Volatile.Read(ref _directCheck);
        if (directCheck is null)
        {
            return false;
        }

        try
        {
            return directCheck(value);
        }
        catch (Exception ex) when (!ConstructorReplayValidatorCompiler.IsFatal(ex))
        {
            return false;
        }
    }

    private void Replay<T>(
        ReadOnlyMemory<byte> serialized,
        IBufferWriter<byte> destination,
        MessagePackSerializerOptions options,
        bool dispatchesToRuntimeType)
    {
        var reader = new MessagePackReader(serialized);
        if (dispatchesToRuntimeType)
        {
            // The declared formatter wrote a type discriminator that only it can read back.
            var replayed = MessagePackSerializer.Deserialize<T>(ref reader, options);
            ThrowIfTrailingBytes(serialized.Length, reader.Consumed);
            MessagePackSerializer.Serialize(destination, replayed, options);
            return;
        }

        var codec = RuntimeTypeCodec.For(type);
        var runtimeReplayed = codec.Deserialize(ref reader, options);
        ThrowIfTrailingBytes(serialized.Length, reader.Consumed);
        codec.Serialize(destination, runtimeReplayed, options);
    }

    private void CountSuccessfulReplay()
    {
        // Racing increments can only postpone this optional optimization.
        if (_creationState != 0 || ++_successfulReplays < CompilationThreshold ||
            Interlocked.CompareExchange(ref _creationState, 1, 0) != 0)
        {
            return;
        }

        Volatile.Write(ref _directCheck, ConstructorReplayDirectCheckCompiler.TryCreate(type, shape));
    }

    private static void ThrowIfTrailingBytes(int totalLength, long bytesRead)
    {
        if (bytesRead != totalLength)
        {
            throw new MessagePackSerializationException("Trailing bytes after serialized value.");
        }
    }
}
