using System.Buffers;
using System.Reflection;
using System.Runtime.CompilerServices;
using MessagePack;

namespace DotBoxD.Codecs.MessagePack;

/// <summary>
/// Compares the get-only values of a type one by one, for when its wire bytes differ after a round trip.
/// </summary>
internal sealed class ConstructorReplayGetOnlyValues
{
    private const BindingFlags Instance =
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly;

    private readonly PropertyInfo[]? _properties;

    private ConstructorReplayGetOnlyValues(PropertyInfo[]? properties) => _properties = properties;

    /// <summary>Covers nothing when a value exists that is not a public scalar.</summary>
    public static ConstructorReplayGetOnlyValues Create(Type type)
    {
        var properties = new List<PropertyInfo>();
        for (var level = type; level is not null && level != typeof(object); level = level.BaseType)
        {
            if (level.GetFields(Instance).Any(IsHiddenState))
            {
                return new(null);
            }

            foreach (var property in level.GetProperties(Instance))
            {
                if (!IsSerializedGetOnly(property))
                {
                    continue;
                }

                if (!IsPublicScalar(property))
                {
                    return new(null);
                }

                properties.Add(property);
            }
        }

        return new([.. properties]);
    }

    public bool AreUnchanged(object value, object replayed, MessagePackSerializerOptions options)
    {
        try
        {
            return _properties is not null && _properties.All(property =>
                AreEqual(property.PropertyType, property.GetValue(value), property.GetValue(replayed), options));
        }
        catch (Exception ex) when (!ConstructorReplayValidatorCompiler.IsFatal(ex))
        {
            // Includes values that no formatter can write on their own.
            return false;
        }
    }

    private static bool IsHiddenState(FieldInfo field) =>
        (!field.IsPublic || field.IsInitOnly) &&
        !field.IsDefined(typeof(CompilerGeneratedAttribute), false) &&
        !ConstructorReplayMembers.IsIgnored(field);

    private static bool IsSerializedGetOnly(PropertyInfo property) =>
        property.GetSetMethod() is null &&
        property.GetIndexParameters().Length == 0 &&
        property.Name != "EqualityContract" &&
        !ConstructorReplayMembers.IsIgnored(property);

    // A collection or nested object means that the bytes of settable members are checked as well.
    private static bool IsPublicScalar(PropertyInfo property) =>
        property.GetGetMethod() is not null &&
        ConstructorReplayValidatorCompiler.SupportsTypedEquality(property.PropertyType) &&
        !property.IsDefined(typeof(MessagePackFormatterAttribute), true);

    private static bool AreEqual(Type type, object? left, object? right, MessagePackSerializerOptions options)
    {
        // Equality would ignore differences that the wire keeps, such as DateTime.Kind.
        var codec = RuntimeTypeCodec.For(type);
        var leftBytes = new ArrayBufferWriter<byte>();
        var rightBytes = new ArrayBufferWriter<byte>();
        codec.Serialize(leftBytes, left, options);
        codec.Serialize(rightBytes, right, options);
        return leftBytes.WrittenSpan.SequenceEqual(rightBytes.WrittenSpan);
    }
}
