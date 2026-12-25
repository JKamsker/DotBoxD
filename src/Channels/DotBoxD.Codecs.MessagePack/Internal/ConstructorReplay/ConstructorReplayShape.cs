using System.Reflection;
using MessagePack;

namespace DotBoxD.Codecs.MessagePack;

/// <summary>
/// The constructor MessagePack's object formatters call for a type, and the members that feed it.
/// </summary>
internal sealed class ConstructorReplayShape
{
    private ConstructorReplayShape(
        ConstructorInfo? constructor,
        PropertyInfo[] parameterProperties,
        PropertyInfo[] boundProperties,
        bool requiresFormatter,
        bool bindsEveryMember)
    {
        Constructor = constructor;
        ParameterProperties = parameterProperties;
        BoundProperties = boundProperties;
        RequiresFormatter = requiresFormatter;
        BindsEveryMember = bindsEveryMember;
    }

    /// <summary>Null when members differ only by case, so no binding can be trusted.</summary>
    public ConstructorInfo? Constructor { get; }

    public PropertyInfo[] ParameterProperties { get; }

    /// <summary>The constructor-bound properties that have no setter to restore a changed value.</summary>
    public PropertyInfo[] BoundProperties { get; }

    /// <summary>True when only a formatter round trip can compare the values.</summary>
    public bool RequiresFormatter { get; }

    /// <summary>True when every serialized member is a constructor argument.</summary>
    public bool BindsEveryMember { get; }

    /// <summary>Returns null when construction cannot change a get-only value.</summary>
    public static ConstructorReplayShape? TryCreate(Type type)
    {
        if (!type.IsClass || type == typeof(string) ||
            !type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Any(IsGetOnly) ||
            ConstructorReplayMembers.TryCreate(type) is not { } members ||
            !TrySelectConstructor(type, members, out var constructor, out var bound, out var isAmbiguous))
        {
            return null;
        }

        if (isAmbiguous)
        {
            return new(null, [], [], requiresFormatter: false, bindsEveryMember: false);
        }

        var properties = bound.OfType<PropertyInfo>().ToArray();
        var boundProperties = properties.Where(IsGetOnly).ToArray();
        if (boundProperties.Length == 0)
        {
            return null;
        }

        var bindsField = properties.Length != bound.Length;
        return new(
            constructor,
            properties,
            boundProperties,
            bindsField || boundProperties.Any(static property =>
                !ConstructorReplayValidatorCompiler.SupportsTypedEquality(property.PropertyType)),
            !bindsField && members.All.All(member =>
                bound.Contains(member) || member is PropertyInfo { SetMethod: null } && !IsExplicit(member)));
    }

    private static bool TrySelectConstructor(
        Type type,
        ConstructorReplayMembers members,
        out ConstructorInfo constructor,
        out MemberInfo[] bound,
        out bool isAmbiguous)
    {
        const BindingFlags Instance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        var allowPrivate = type.GetCustomAttributes<MessagePackObjectAttribute>()
            .Any(static contract => contract.AllowPrivate);
        var all = type.GetConstructors(Instance);
        var attributed = all.Where(static candidate =>
            candidate.IsDefined(typeof(SerializationConstructorAttribute), false)).ToArray();
        // An attributed constructor is the only candidate: MessagePack fails instead of trying another.
        IEnumerable<ConstructorInfo> candidates = attributed.Length > 0
            ? attributed
            : all.Where(candidate => allowPrivate || candidate.IsPublic)
                .OrderByDescending(static candidate => candidate.GetParameters().Length);
        foreach (var candidate in candidates)
        {
            if (members.TryBind(candidate.GetParameters(), out bound, out isAmbiguous))
            {
                constructor = candidate;
                return true;
            }
        }

        constructor = null!;
        bound = [];
        isAmbiguous = false;
        return false;
    }

    private static bool IsGetOnly(PropertyInfo property) =>
        property.GetMethod is { IsStatic: false } &&
        property.SetMethod is null &&
        property.GetIndexParameters().Length == 0;

    // Contractless formatters omit members they cannot write back. Explicit contracts still serialize them.
    private static bool IsExplicit(MemberInfo member) =>
        member.IsDefined(typeof(KeyAttribute), true) ||
        member.IsDefined(typeof(System.Runtime.Serialization.DataMemberAttribute), true);
}
