using System.Buffers;
using System.Reflection;
using DotBoxD.Services.Buffers;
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
    private const int MaxDisagreements = 16;

    private Func<object, bool>? _directCheck;
    private int _successfulReplays;
    private int _creationState;
    private int _disagreements;

    internal bool HasDirectCheck => Volatile.Read(ref _directCheck) is not null;

    /// <summary>Validates the value and writes it. Nothing is written when either step fails.</summary>
    public void Serialize<T>(
        IBufferWriter<byte> writer,
        T value,
        MessagePackSerializerOptions options,
        ConstructorReplayDecision decision,
        bool dispatchesToRuntimeType)
    {
        // A base-declared value only writes the base members, which the direct check does not model.
        var modelsWire = (dispatchesToRuntimeType || typeof(T) == type) &&
            shape.Constructor is not null &&
            !(decision.AllowsPrivate && shape.HasPrivateState);
        if (modelsWire && PassesDirectCheck(value!, options, decision))
        {
            using var buffer = new PooledBufferWriter();
            MessagePackSerializer.Serialize(buffer, value, options);
            writer.Write(buffer.WrittenMemory.Span);
            return;
        }

        var serialized = new ArrayBufferWriter<byte>();
        MessagePackSerializer.Serialize(serialized, value, options);
        ValidateRoundTrip(value!, serialized, options, dispatchesToRuntimeType);
        writer.Write(serialized.WrittenSpan);
        if (modelsWire)
        {
            CountSuccessfulReplay();
        }
    }

    // The round trip stays authoritative: the direct check only proves that nothing changed.
    private bool PassesDirectCheck(object value, MessagePackSerializerOptions options, ConstructorReplayDecision decision)
    {
        var directCheck = Volatile.Read(ref _directCheck);
        if (directCheck is null || !decision.PreservesArguments(shape.ParameterProperties, options))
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

    private void ValidateRoundTrip(
        object value,
        ArrayBufferWriter<byte> serialized,
        MessagePackSerializerOptions options,
        bool dispatchesToRuntimeType)
    {
        var codec = RuntimeTypeCodec.For(type);
        if (dispatchesToRuntimeType)
        {
            // The declared formatter may add a type discriminator around the bytes that matter here.
            serialized = new ArrayBufferWriter<byte>();
            codec.Serialize(serialized, value, options);
        }

        var reader = new MessagePackReader(serialized.WrittenMemory);
        var replayed = codec.Deserialize(ref reader, options);
        if (reader.Consumed != serialized.WrittenCount)
        {
            throw new MessagePackSerializationException("Trailing bytes after serialized value.");
        }

        var replayedSerialized = new ArrayBufferWriter<byte>();
        codec.Serialize(replayedSerialized, replayed, options);
        if (!serialized.WrittenSpan.SequenceEqual(replayedSerialized.WrittenSpan) ||
            replayed is not null && shape.CollidingProperties.Length != 0 && LosesCollidingProperty(value, replayed))
        {
            ConstructorReplayGuard.ThrowChangingValues(type);
        }
    }

    private bool LosesCollidingProperty(object value, object replayed)
    {
        try
        {
            return shape.CollidingProperties.Any(property =>
                !Equals(property.GetValue(value), property.GetValue(replayed)));
        }
        catch (TargetInvocationException)
        {
            return true;
        }
    }

    // Racing updates can only postpone these optional optimizations.
    private void CountSuccessfulReplay()
    {
        if (_creationState != 0)
        {
            if (_directCheck is not null && ++_disagreements >= MaxDisagreements)
            {
                Volatile.Write(ref _directCheck, null);
            }

            return;
        }

        if (++_successfulReplays >= CompilationThreshold &&
            Interlocked.CompareExchange(ref _creationState, 1, 0) == 0)
        {
            Volatile.Write(ref _directCheck, ConstructorReplayDirectCheckCompiler.TryCreate(type, shape));
        }
    }
}
