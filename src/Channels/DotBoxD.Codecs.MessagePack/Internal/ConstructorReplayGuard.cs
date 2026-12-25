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

    private readonly ConstructorInfo? _constructor;
    private readonly PropertyInfo[] _parameterProperties;
    private readonly PropertyInfo[] _boundProperties;
    private readonly SerializedConstructorReplay? _serializedReplay;
    private Func<object, bool>? _validator;
    private int _successfulReplays;
    private int _validatorCreationState;

    private ConstructorReplayGuard(ConstructorReplayShape? shape, SerializedConstructorReplay? serializedReplay)
    {
        _constructor = shape?.Constructor;
        _parameterProperties = shape?.ParameterProperties ?? [];
        _boundProperties = shape?.BoundProperties ?? [];
        _serializedReplay = serializedReplay;
    }

    public static bool TrySerialize<T>(
        IBufferWriter<byte> writer,
        T value,
        MessagePackSerializerOptions options)
    {
        if (value is null)
        {
            return false;
        }

        var declaredType = typeof(T);
        if (ShouldBypass(declaredType))
        {
            return false;
        }

        var runtimeType = declaredType.IsSealed ? declaredType : value.GetType();
        if (ShouldBypass(runtimeType))
        {
            return false;
        }

        var guard = runtimeType == declaredType
            ? GetOrAddDeclaredTypeGuard<T>(declaredType)
            : Guards.GetValue(runtimeType, Create);
        return !ReferenceEquals(guard, None) &&
            ConstructorReplayPolicy.InfersConstructor<T>(runtimeType, options, out var dispatchesToRuntimeType) &&
            guard.TrySerializeInferred(writer, value, options, dispatchesToRuntimeType);
    }

    internal bool TrySerializeInferred<T>(
        IBufferWriter<byte> writer,
        T value,
        MessagePackSerializerOptions options,
        bool dispatchesToRuntimeType)
    {
        if (_constructor is null)
        {
            ThrowChangingValues(value!.GetType());
        }
        if (_serializedReplay is not null)
        {
            return _serializedReplay.TrySerialize(writer, value, options, dispatchesToRuntimeType);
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
                _constructor!,
                _parameterProperties,
                _boundProperties);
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
                shape.RequiresFormatter ? new SerializedConstructorReplay(type, shape) : null);
    }

    private void ThrowIfConstructorReplayChangesValues<T>(T value)
    {
        try
        {
            var replayed = InvokeConstructor(value);
            for (var i = 0; i < _boundProperties.Length; i++)
            {
                var property = _boundProperties[i];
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
        var arguments = new object?[_parameterProperties.Length];
        for (var i = 0; i < _parameterProperties.Length; i++)
        {
            arguments[i] = _parameterProperties[i].GetValue(value);
        }

        return _constructor!.Invoke(arguments);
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
