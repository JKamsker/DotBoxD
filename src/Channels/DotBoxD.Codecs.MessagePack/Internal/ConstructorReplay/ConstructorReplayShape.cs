using System.Reflection;
using System.Runtime.CompilerServices;
using MessagePack;

namespace DotBoxD.Codecs.MessagePack;

/// <summary>
/// Predicts which constructor MessagePack's object formatters call for a type. The dynamic, private-access
/// and source-generated formatters choose differently, so a prediction is only used when they all agree.
/// Everything else is left to a round trip through the effective formatter.
/// </summary>
internal sealed class ConstructorReplayShape
{
    private ConstructorReplayShape(
        ConstructorInfo? constructor,
        PropertyInfo[] parameterProperties,
        PropertyInfo[] boundProperties,
        bool requiresFormatter,
        bool bindsByPosition,
        bool bindsEveryMember,
        bool hasPrivateState,
        bool writesPlainMap,
        Type lastMemberOwner,
        PropertyInfo[] collidingProperties)
    {
        Constructor = constructor;
        ParameterProperties = parameterProperties;
        BoundProperties = boundProperties;
        RequiresFormatter = requiresFormatter;
        BindsByPosition = bindsByPosition;
        BindsEveryMember = bindsEveryMember;
        HasPrivateState = hasPrivateState;
        WritesPlainMap = writesPlainMap;
        LastMemberOwner = lastMemberOwner;
        CollidingProperties = collidingProperties;
    }

    /// <summary>Null when the constructor cannot be predicted.</summary>
    public ConstructorInfo? Constructor { get; }

    public PropertyInfo[] ParameterProperties { get; }

    /// <summary>The constructor-bound properties that have no setter to restore a changed value.</summary>
    public PropertyInfo[] BoundProperties { get; }

    /// <summary>True when values need more than typed equality to compare.</summary>
    public bool RequiresFormatter { get; }

    /// <summary>True when integer keys decide which member each constructor argument comes from.</summary>
    public bool BindsByPosition { get; }

    /// <summary>True when every serialized member is a constructor argument.</summary>
    public bool BindsEveryMember { get; }

    /// <summary>True when a formatter with private access could see more than this prediction covers.</summary>
    public bool HasPrivateState { get; }

    /// <summary>
    /// True for unattributed types that write every public member. Contracts may order or omit members
    /// differently in the formatters of a type and its base.
    /// </summary>
    public bool WritesPlainMap { get; }

    /// <summary>The most derived type that adds a serialized member.</summary>
    public Type LastMemberOwner { get; }

    /// <summary>
    /// Properties whose names differ only by case. MessagePack binds one of them and can silently omit the
    /// others from the wire, where a round trip cannot notice.
    /// </summary>
    public PropertyInfo[] CollidingProperties { get; }

    /// <summary>Returns null when no formatter can change a get-only value.</summary>
    public static ConstructorReplayShape? TryCreate(Type type)
    {
        if (!HasGetOnlyProperty(type))
        {
            return null;
        }

        var hasPrivateState = DetectPrivateState(type);
        if (hasPrivateState && SerializesPrivateState(type) ||
            ConstructorReplayMembers.TryCreate(type) is not { } members ||
            !TryPredictConstructor(type, members, out var constructor, out var bound) ||
            LosesKeyedMember(type, members, bound))
        {
            return new(null, [], [], false, false, false, true, false, type, GetCollidingProperties(type));
        }

        var boundProperties = bound.OfType<PropertyInfo>().Where(property => IsGetOnly(type, property)).ToArray();
        return boundProperties.Length == 0 && !hasPrivateState
            ? null
            : CreatePredicted(members, constructor, bound, boundProperties, hasPrivateState);
    }

    private static bool HasGetOnlyProperty(Type type) =>
        type.IsClass && type != typeof(string) &&
        type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Any(property => IsGetOnly(type, property));

    private static ConstructorReplayShape CreatePredicted(
        ConstructorReplayMembers members,
        ConstructorInfo constructor,
        MemberInfo[] bound,
        PropertyInfo[] boundProperties,
        bool hasPrivateState)
    {
        var properties = bound.OfType<PropertyInfo>().ToArray();
        var bindsField = properties.Length != bound.Length;
        return new(
            constructor,
            properties,
            boundProperties,
            bindsField || boundProperties.Any(static property =>
                !ConstructorReplayValidatorCompiler.SupportsTypedEquality(property.PropertyType)),
            members.BindsByPosition,
            !bindsField && members.All.All(member =>
                bound.Contains(member) || !members.IsContract && !IsWritable(member)),
            hasPrivateState,
            !members.IsContract && members.All.All(member => bound.Contains(member) || IsWritable(member)),
            members.All.Select(static member => member.DeclaringType!)
                .Aggregate(typeof(object), static (last, owner) => last.IsAssignableFrom(owner) ? owner : last),
            []);
    }

    // Explicit keys put a member on the wire even when the chosen constructor drops it. Another constructor
    // that takes it shows that the value is state, not something the type computes.
    private static bool LosesKeyedMember(Type type, ConstructorReplayMembers members, MemberInfo[] bound) =>
        members.IsContract &&
        members.All.OfType<PropertyInfo>().Any(property =>
            IsGetOnly(type, property) && !bound.Contains(property) &&
            type.GetConstructors().SelectMany(static constructor => constructor.GetParameters()).Any(parameter =>
                string.Equals(parameter.Name, property.Name, StringComparison.OrdinalIgnoreCase) &&
                parameter.ParameterType.IsAssignableFrom(property.PropertyType)));

    private static PropertyInfo[] GetCollidingProperties(Type type) =>
        type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(static property => property.GetGetMethod() is not null && property.GetIndexParameters().Length == 0)
            .GroupBy(static property => property.Name, StringComparer.OrdinalIgnoreCase)
            .Where(static group => group.Skip(1).Any())
            .SelectMany(static group => group)
            .ToArray();

    private static bool TryPredictConstructor(
        Type type,
        ConstructorReplayMembers members,
        out ConstructorInfo constructor,
        out MemberInfo[] bound)
    {
        var all = type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        var attributed = all.Where(static candidate =>
            candidate.IsDefined(typeof(SerializationConstructorAttribute), false)).ToArray();
        // An attributed constructor is the only candidate: MessagePack fails instead of trying another.
        IEnumerable<ConstructorInfo> candidates = attributed.Length > 0
            ? attributed
            : all.Where(static candidate => candidate.IsPublic)
                .OrderByDescending(static candidate => candidate.GetParameters().Length);
        foreach (var candidate in candidates)
        {
            var bindings = candidate.GetParameters().Select(members.Bind).ToArray();
            if (bindings.All(static binding => binding.Member is not null))
            {
                constructor = candidate;
                bound = bindings.Select(static binding => binding.Member!).ToArray();
                return true;
            }

            if (!bindings.Any(static binding => binding.Member is null && !binding.IsUnknown))
            {
                // Some formatters would accept this constructor and others would skip it.
                break;
            }
        }

        constructor = null!;
        bound = [];
        return false;
    }

    // Formatters with private access also use non-public members, accessors and constructors.
    private static bool DetectPrivateState(Type type)
    {
        const BindingFlags NonPublic = BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        if (type.GetConstructors(NonPublic).Any(constructor => !IsCopyConstructor(type, constructor)))
        {
            return true;
        }

        for (var level = type; level is not null && level != typeof(object); level = level.BaseType)
        {
            if (level.GetFields(NonPublic).Any(static field => !field.IsDefined(typeof(CompilerGeneratedAttribute), false)) ||
                level.GetProperties(NonPublic).Any(static property => property.Name != "EqualityContract") ||
                level.GetProperties(NonPublic | BindingFlags.Public).Any(static property =>
                    property.SetMethod is { IsPublic: false }))
            {
                return true;
            }
        }

        return false;
    }

    private static bool SerializesPrivateState(Type type) =>
        HasPrivateKey(type) ||
        type.GetCustomAttributes<MessagePackObjectAttribute>().Any(static contract => contract.AllowPrivate);

    // The source generator uses these members even when the contract does not allow private access.
    private static bool HasPrivateKey(Type type)
    {
        const BindingFlags NonPublic = BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        for (var level = type; level is not null && level != typeof(object); level = level.BaseType)
        {
            if (level.GetFields(NonPublic).Any(ConstructorReplayMembers.HasKey) ||
                level.GetProperties(NonPublic).Any(ConstructorReplayMembers.HasKey))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsCopyConstructor(Type type, ConstructorInfo constructor)
    {
        var parameters = constructor.GetParameters();
        return parameters.Length == 1 && parameters[0].ParameterType == type;
    }

    // Reflection hides a private setter from derived types, so it counts as get-only there.
    private static bool IsGetOnly(Type type, PropertyInfo property) =>
        property.GetMethod is { IsStatic: false } &&
        (property.SetMethod is null || property.SetMethod.IsPrivate && property.DeclaringType != type) &&
        property.GetIndexParameters().Length == 0;

    private static bool IsWritable(MemberInfo member) =>
        member is PropertyInfo property
            ? property.GetSetMethod() is not null
            : !((FieldInfo)member).IsInitOnly;
}
