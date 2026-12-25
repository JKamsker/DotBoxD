using System.Reflection;
using System.Runtime.CompilerServices;

namespace DotBoxD.Codecs.MessagePack;

/// <summary>
/// Compares the get-only values of a type directly, for when its wire bytes differ after a round trip.
/// </summary>
internal sealed class ConstructorReplayGetOnlyValues
{
    private const BindingFlags Instance =
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly;

    private readonly PropertyInfo[]? _properties;

    private ConstructorReplayGetOnlyValues(PropertyInfo[]? properties) => _properties = properties;

    /// <summary>Covers nothing when a value exists that cannot be read or compared here.</summary>
    public static ConstructorReplayGetOnlyValues Create(Type type)
    {
        var properties = new List<PropertyInfo>();
        for (var level = type; level is not null && level != typeof(object); level = level.BaseType)
        {
            if (level.GetFields(Instance).Any(static field =>
                (!field.IsPublic || field.IsInitOnly) &&
                !field.IsDefined(typeof(CompilerGeneratedAttribute), false) &&
                !ConstructorReplayMembers.IsIgnored(field)))
            {
                return new(null);
            }

            foreach (var property in level.GetProperties(Instance))
            {
                if (property.GetSetMethod() is not null ||
                    property.GetIndexParameters().Length != 0 ||
                    property.Name == "EqualityContract" ||
                    ConstructorReplayMembers.IsIgnored(property))
                {
                    continue;
                }

                if (property.GetGetMethod() is null ||
                    !ConstructorReplayValidatorCompiler.SupportsTypedEquality(property.PropertyType))
                {
                    return new(null);
                }

                properties.Add(property);
            }
        }

        return new([.. properties]);
    }

    public bool AreUnchanged(object value, object replayed)
    {
        try
        {
            return _properties is not null &&
                _properties.All(property => Equals(property.GetValue(value), property.GetValue(replayed)));
        }
        catch (TargetInvocationException)
        {
            return false;
        }
    }
}
