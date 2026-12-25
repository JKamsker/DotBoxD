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

    private ConstructorReplayGetOnlyValues? _getOnlyValues;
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
        var isPredicted = shape.Constructor is not null && !(decision.AllowsPrivate && shape.HasPrivateState);
        // A base-declared value only writes the base members, which the direct check does not model.
        var allowsDirectCheck = isPredicted && (dispatchesToRuntimeType || typeof(T) == type);
        var directCheck = allowsDirectCheck ? GetDirectCheck(decision, options) : null;
        if (directCheck is not null && Passes(directCheck, value!))
        {
            using var buffer = new PooledBufferWriter();
            MessagePackSerializer.Serialize(buffer, value, options);
            writer.Write(buffer.WrittenMemory.Span);
            return;
        }

        var serialized = new ArrayBufferWriter<byte>();
        MessagePackSerializer.Serialize(serialized, value, options);
        ValidateRoundTrip(value!, serialized, options, dispatchesToRuntimeType, isPredicted);
        if (allowsDirectCheck)
        {
            CountRoundTrip(disagrees: directCheck is not null);
        }

        writer.Write(serialized.WrittenSpan);
    }

    // The check needs formatters that hand the constructor the same values.
    private Func<object, bool>? GetDirectCheck(ConstructorReplayDecision decision, MessagePackSerializerOptions options)
    {
        var directCheck = Volatile.Read(ref _directCheck);
        return directCheck is not null && decision.PreservesArguments(shape.ParameterProperties, options)
            ? directCheck
            : null;
    }

    private void CountRoundTrip(bool disagrees)
    {
        if (disagrees)
        {
            CountDisagreement();
        }
        else
        {
            CountSuccessfulReplay();
        }
    }

    // The round trip stays authoritative: the direct check only proves that nothing changed.
    private static bool Passes(Func<object, bool> directCheck, object value)
    {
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
        bool dispatchesToRuntimeType,
        bool isPredicted)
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
        // A predicted type only gets here when a bound value has to be compared by its wire bytes.
        if (!serialized.WrittenSpan.SequenceEqual(replayedSerialized.WrittenSpan) &&
                (isPredicted ||
                    !IsReordered(serialized.WrittenSpan, replayedSerialized.WrittenSpan) ||
                    !KeepsGetOnlyValues(value, replayed, options)) ||
            replayed is not null && shape.CollidingProperties.Length != 0 && LosesCollidingProperty(value, replayed))
        {
            ConstructorReplayGuard.ThrowChangingValues(type);
        }
    }

    // An unordered collection in a settable member may come back in another order, with the same bytes.
    private static bool IsReordered(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right)
    {
        if (left.Length != right.Length)
        {
            return false;
        }

        var counts = new int[256];
        for (var i = 0; i < left.Length; i++)
        {
            counts[left[i]]++;
            counts[right[i]]--;
        }

        return Array.TrueForAll(counts, static count => count == 0);
    }

    private bool KeepsGetOnlyValues(object value, object? replayed, MessagePackSerializerOptions options) =>
        replayed is not null &&
        (_getOnlyValues ??= ConstructorReplayGetOnlyValues.Create(type)).AreUnchanged(value, replayed, options);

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

    // Racing updates to these counters can only postpone or drop an optional optimization.
    private void CountSuccessfulReplay()
    {
        if (_creationState == 0 && ++_successfulReplays >= CompilationThreshold &&
            Interlocked.CompareExchange(ref _creationState, 1, 0) == 0)
        {
            Volatile.Write(ref _directCheck, ConstructorReplayDirectCheckCompiler.TryCreate(type, shape));
        }
    }

    // A check that keeps declining valid values only adds to the cost of the round trip.
    private void CountDisagreement()
    {
        if (++_disagreements >= MaxDisagreements)
        {
            Volatile.Write(ref _directCheck, null);
        }
    }
}
