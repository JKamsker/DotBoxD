using System.Reflection;
using System.Runtime.Serialization;
using MessagePack;

namespace DotBoxD.Codecs.MessagePack;

/// <summary>
/// The public serialized members of a type, keyed the way MessagePack's object formatters key them.
/// </summary>
internal sealed class ConstructorReplayMembers
{
    private const BindingFlags DeclaredPublic =
        BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly;

    private readonly Member[] _members;

    private ConstructorReplayMembers(bool isContract, bool bindsByPosition, Member[] members)
    {
        IsContract = isContract;
        BindsByPosition = bindsByPosition;
        _members = members;
    }

    /// <summary>True for attributed types, which a source-generated formatter can also handle.</summary>
    public bool IsContract { get; }

    public bool BindsByPosition { get; }

    public IEnumerable<MemberInfo> All => _members.Select(static member => member.Info);

    /// <summary>
    /// Returns null for layouts that MessagePack rejects, or whose keys depend on its enumeration order.
    /// </summary>
    public static ConstructorReplayMembers? TryCreate(Type type)
    {
        if (!TryGetCandidates(type, out var candidates))
        {
            return null;
        }

        var contract = type.GetCustomAttributes<MessagePackObjectAttribute>().FirstOrDefault();
        var isDataContract = contract is null && type.GetCustomAttribute<DataContractAttribute>() is not null;
        if (contract is null ? !isDataContract : contract.KeyAsPropertyName)
        {
            return new(
                contract is not null,
                bindsByPosition: false,
                candidates.Select(static info => new Member(info, null, info.Name)).ToArray());
        }

        return TryGetKeyedMembers(candidates, isDataContract) is { } members ? CreateKeyed(members) : null;
    }

    private static List<Member>? TryGetKeyedMembers(List<MemberInfo> candidates, bool isDataContract)
    {
        var members = new List<Member>();
        foreach (var info in candidates)
        {
            var key = isDataContract ? GetDataContractKey(info) : info.GetCustomAttribute<KeyAttribute>(true);
            if (key is not null)
            {
                members.Add(new Member(info, key.IntKey, key.StringKey));
            }
            else if (!isDataContract)
            {
                return null;
            }
        }

        return members;
    }

    private static ConstructorReplayMembers? CreateKeyed(List<Member> members)
    {
        var bindsByPosition = members.Count == 0 || members[0].Position is not null;
        var hasMixedKeys = members.Any(member => (member.Position is not null) != bindsByPosition);
        var distinctKeys = bindsByPosition
            ? members.Select(static member => member.Position).Distinct().Count()
            : members.Select(static member => member.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        return hasMixedKeys || distinctKeys != members.Count
            ? null
            : new(true, bindsByPosition, members.OrderBy(static member => member.Position ?? 0).ToArray());
    }

    /// <summary>The member MessagePack passes to a parameter, if every kind of object formatter agrees on it.</summary>
    public MemberBinding Bind(ParameterInfo parameter)
    {
        MemberInfo? member;
        if (BindsByPosition)
        {
            member = parameter.Position < _members.Length ? _members[parameter.Position].Info : null;
        }
        else
        {
            // The dynamic formatter prefers a matching key. The source-generated one only knows the member name.
            var byKey = Find(candidate => candidate.Name, parameter.Name);
            var byMemberName = Find(candidate => candidate.Info.Name, parameter.Name);
            if (byKey is not null && byKey != byMemberName)
            {
                return MemberBinding.Unknown;
            }

            member = byMemberName;
        }

        if (member is null)
        {
            return MemberBinding.None;
        }

        var memberType = GetMemberType(member);
        return memberType == parameter.ParameterType ? new(member)
            : IsContract ? MemberBinding.Unknown
            : !parameter.ParameterType.IsAssignableFrom(memberType) ? MemberBinding.None
            // MessagePack boxes a value, but passes it to a Nullable<T> parameter without the conversion it needs.
            : parameter.ParameterType.IsValueType ? MemberBinding.Unknown
            : new(member);
    }

    private MemberInfo? Find(Func<Member, string?> getName, string? name)
    {
        foreach (var member in _members)
        {
            if (string.Equals(getName(member), name, StringComparison.OrdinalIgnoreCase))
            {
                return member.Info;
            }
        }

        return null;
    }

    private static bool TryGetCandidates(Type type, out List<MemberInfo> candidates)
    {
        candidates = [];
        var names = new Dictionary<string, MemberInfo>(StringComparer.OrdinalIgnoreCase);
        for (var level = type; level is not null && level != typeof(object); level = level.BaseType)
        {
            foreach (var member in GetDeclaredMembers(level))
            {
                if (names.TryGetValue(member.Name, out var derived))
                {
                    if (IsPlainOverride(derived, member))
                    {
                        continue;
                    }

                    return false;
                }

                names.Add(member.Name, member);
                if (IsIgnored(member))
                {
                    continue;
                }

                // A member without a public getter still takes a position, but cannot feed a parameter.
                if (member is PropertyInfo candidate && candidate.GetGetMethod() is null)
                {
                    return false;
                }

                candidates.Add(member);
            }
        }

        return true;
    }

    private static IEnumerable<MemberInfo> GetDeclaredMembers(Type level) =>
        level.GetProperties(DeclaredPublic)
            .Where(static property => property.GetIndexParameters().Length == 0)
            .Concat<MemberInfo>(level.GetFields(DeclaredPublic));

    private static bool IsPlainOverride(MemberInfo derived, MemberInfo overridden) =>
        derived is PropertyInfo property && overridden is PropertyInfo baseProperty &&
        property.Name == baseProperty.Name &&
        property.PropertyType == baseProperty.PropertyType &&
        property.GetGetMethod() is { } getter && baseProperty.GetGetMethod() is { } baseGetter &&
        getter.GetBaseDefinition() == baseGetter.GetBaseDefinition() &&
        !HasSerializationAttribute(derived) && !HasSerializationAttribute(overridden) &&
        HaveSameKey(property.GetCustomAttribute<KeyAttribute>(true), baseProperty.GetCustomAttribute<KeyAttribute>(true));

    private static bool HaveSameKey(KeyAttribute? left, KeyAttribute? right) =>
        left?.IntKey == right?.IntKey && left?.StringKey == right?.StringKey;

    private static bool HasSerializationAttribute(MemberInfo member) =>
        IsIgnored(member) ||
        member.IsDefined(typeof(DataMemberAttribute), false) ||
        member.IsDefined(typeof(MessagePackFormatterAttribute), false);

    internal static bool HasKey(MemberInfo member) =>
        member.IsDefined(typeof(KeyAttribute), false) || member.IsDefined(typeof(DataMemberAttribute), false);

    internal static bool IsIgnored(MemberInfo member) =>
        member.IsDefined(typeof(IgnoreMemberAttribute), false) ||
        member.IsDefined(typeof(IgnoreDataMemberAttribute), false) ||
        member.IsDefined(typeof(NonSerializedAttribute), false);

    private static KeyAttribute? GetDataContractKey(MemberInfo member) =>
        member.GetCustomAttribute<DataMemberAttribute>(true) is not { } attribute
            ? null
            : attribute.Order != -1
                ? new KeyAttribute(attribute.Order)
                : new KeyAttribute(attribute.Name ?? member.Name);

    private static Type GetMemberType(MemberInfo member) =>
        member is PropertyInfo property ? property.PropertyType : ((FieldInfo)member).FieldType;

    internal readonly struct MemberBinding
    {
        public MemberBinding(MemberInfo member) => Member = member;

        private MemberBinding(bool isUnknown)
        {
            Member = null;
            IsUnknown = isUnknown;
        }

        public static MemberBinding None => default;

        public static MemberBinding Unknown => new(isUnknown: true);

        public MemberInfo? Member { get; }

        public bool IsUnknown { get; }
    }

    private readonly struct Member(MemberInfo info, int? position, string? name)
    {
        public MemberInfo Info { get; } = info;

        public int? Position { get; } = position;

        public string? Name { get; } = name;
    }
}
