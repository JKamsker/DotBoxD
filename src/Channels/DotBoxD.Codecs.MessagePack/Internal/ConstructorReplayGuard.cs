using System.Buffers;
using System.Reflection;
using System.Runtime.CompilerServices;
using MessagePack;

namespace DotBoxD.Codecs.MessagePack;

internal sealed class ConstructorReplayGuard
{
    // Share validation across declared types without keeping unloaded plugin payload types alive.
    private static readonly ConditionalWeakTable<Type, ConstructorReplayGuard> Guards = new();
    private static readonly ConstructorReplayGuard None = new(null, null);

    private readonly ConstructorReplayShape? _shape;
    private readonly SerializedConstructorReplay? _serializedReplay;
    private Func<object, bool>? _validator;
    private int _successfulReplays;
    private int _validatorCreationState;

    private ConstructorReplayGuard(ConstructorReplayShape? shape, SerializedConstructorReplay? serializedReplay)
    {
        _shape = shape;
        _serializedReplay = serializedReplay;
    }

    public static bool TrySerialize<T>(
        IBufferWriter<byte> writer,
        T value,
        MessagePackSerializerOptions options)
    {
        var declaredType = typeof(T);
        if (value is null || ShouldBypass(declaredType))
        {
            return false;
        }

        var runtimeType = declaredType.IsSealed ? declaredType : value.GetType();
        if (ShouldBypass(runtimeType))
        {
            return false;
        }

        var guard = GetGuard<T>(runtimeType);
        if (ReferenceEquals(guard, None))
        {
            return false;
        }

        var decision = ConstructorReplayPolicy.Resolve<T>(runtimeType, options, out var dispatchesToRuntimeType);
        if (!decision.InfersConstructor)
        {
            return false;
        }

        if (runtimeType != declaredType && !dispatchesToRuntimeType)
        {
            guard = guard.GetBaseDeclaredGuard<T>(runtimeType, options, decision);
        }

        return !ReferenceEquals(guard, None) && guard.TrySerializeInferred(writer, value, options, decision, dispatchesToRuntimeType);
    }

    private static ConstructorReplayGuard GetGuard<T>(Type runtimeType) =>
        runtimeType == typeof(T)
            ? GetOrAddDeclaredTypeGuard<T>(runtimeType)
            : Guards.GetValue(runtimeType, Create);

    // Only the base members are written, so check what the receiver does with them.
    private ConstructorReplayGuard GetBaseDeclaredGuard<T>(
        Type runtimeType,
        MessagePackSerializerOptions options,
        ConstructorReplayDecision decision) =>
        CoversDeclaredBase(typeof(T), runtimeType, options, decision)
            ? this
            : GetOrAddDeclaredTypeGuard<T>(typeof(T));

    // The runtime type's constructor stands in for the base only when it reads the same wire members.
    private bool CoversDeclaredBase(
        Type declaredType,
        Type runtimeType,
        MessagePackSerializerOptions options,
        ConstructorReplayDecision decision) =>
        _shape!.Constructor is not null &&
        !_shape.BindsByPosition &&
        (!_shape.RequiresFormatter ||
            _shape.WritesPlainMap && _shape.LastMemberOwner.IsAssignableFrom(declaredType) &&
            RuntimeTypeCodec.For(runtimeType).GetDecision(options) is { IsResolved: true, InfersConstructor: true }) &&
        !(decision.AllowsPrivate && _shape.HasPrivateState);

    /// <summary>Returns false when the value is valid but still has to be written by the caller.</summary>
    internal bool TrySerializeInferred<T>(
        IBufferWriter<byte> writer,
        T value,
        MessagePackSerializerOptions options,
        ConstructorReplayDecision decision,
        bool dispatchesToRuntimeType)
    {
        var shape = _shape!;
        if (shape.Constructor is null || decision.AllowsPrivate && shape.HasPrivateState)
        {
            // Only the effective formatter knows how it rebuilds this type.
            _serializedReplay!.Serialize(writer, value, options, decision, dispatchesToRuntimeType);
            return true;
        }

        if (shape.BoundProperties.Length == 0)
        {
            return false;
        }

        if (shape.RequiresFormatter)
        {
            _serializedReplay!.Serialize(writer, value, options, decision, dispatchesToRuntimeType);
            return true;
        }

        ValidateSimple(value);
        return false;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void ValidateSimple<T>(T value)
    {
        var fastValidator = _validatorCreationState ==
            ConstructorReplayValidatorAdmission.CreationStartedState
            ? Volatile.Read(ref _validator)
            : null;
        if (fastValidator is not null)
        {
            ValidateFast(fastValidator, value!);
            return;
        }

        ThrowIfConstructorReplayChangesValues(value);
        if (ConstructorReplayValidatorAdmission.TryClaimCreation(
            ref _successfulReplays,
            ref _validatorCreationState))
        {
            ConstructorReplayValidatorAdmission.Publish(
                this,
                ref _successfulReplays,
                ref _validatorCreationState,
                _shape!.Constructor!,
                _shape!.ParameterProperties,
                _shape!.BoundProperties);
        }
    }

    internal void PublishValidator(Func<object, bool> validator) =>
        Volatile.Write(ref _validator, validator);

    private static bool ShouldBypass(Type type) => type.IsValueType || type == typeof(string);

    private static ConstructorReplayGuard GetOrAddDeclaredTypeGuard<T>(Type declaredType)
    {
        var cached = Volatile.Read(ref DeclaredTypeGuardCache<T>.Guard);
        if (cached is not null)
        {
            return cached;
        }

        var resolved = Guards.GetValue(declaredType, Create);
        return Interlocked.CompareExchange(
            ref DeclaredTypeGuardCache<T>.Guard,
            resolved,
            null) ?? resolved;
    }

    private static ConstructorReplayGuard Create(Type type)
    {
        var shape = ConstructorReplayShape.TryCreate(type);
        return shape is null
            ? None
            : new ConstructorReplayGuard(
                shape,
                shape.RequiresFormatter || shape.HasPrivateState ? new SerializedConstructorReplay(type, shape) : null);
    }

    private void ThrowIfConstructorReplayChangesValues<T>(T value)
    {
        try
        {
            var replayed = InvokeConstructor(value);
            for (var i = 0; i < _shape!.BoundProperties.Length; i++)
            {
                var property = _shape!.BoundProperties[i];
                if (!Equals(property.GetValue(value), property.GetValue(replayed)))
                {
                    ThrowChangingValues(value!.GetType());
                }
            }
        }
        catch (TargetInvocationException ex)
        {
            ThrowChangingValues(value!.GetType(), ex.InnerException ?? ex);
            throw;
        }
    }

    private static void ValidateFast(Func<object, bool> validator, object value)
    {
        bool valuesMatch;
        try
        {
            valuesMatch = validator(value);
        }
        catch (Exception ex)
        {
            ThrowChangingValues(value.GetType(), ex);
            return;
        }

        if (!valuesMatch)
        {
            ThrowChangingValues(value.GetType());
        }
    }

    private object InvokeConstructor<T>(T value)
    {
        var arguments = new object?[_shape!.ParameterProperties.Length];
        for (var i = 0; i < _shape!.ParameterProperties.Length; i++)
        {
            arguments[i] = _shape!.ParameterProperties[i].GetValue(value);
        }

        return _shape!.Constructor!.Invoke(arguments);
    }

    internal static void ThrowChangingValues(Type type, Exception? innerException = null) =>
        throw new MessagePackSerializationException(
            $"Type '{type.FullName}' cannot be serialized without changing constructor-bound get-only values.",
            innerException);

    private static class DeclaredTypeGuardCache<T>
    {
        public static ConstructorReplayGuard? Guard;
    }
}
