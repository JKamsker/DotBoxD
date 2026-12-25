using System.Reflection;
using System.Runtime.Serialization;
using MessagePack;

namespace DotBoxD.Codecs.MessagePack;

/// <summary>
/// The serialized members of a type, keyed the way MessagePack's object formatters key them.
/// </summary>
internal sealed class ConstructorReplayMembers
{
    private readonly bool _bindsByPosition;
    private readonly Member[] _members;

    private ConstructorReplayMembers(bool bindsByPosition, Member[] members)
    {
        _bindsByPosition = bindsByPosition;
        _members = members;
    }

    public IEnumerable<MemberInfo> All => _members.Select(static member => member.Info);

    /// <summary>Returns null when MessagePack itself rejects the contract, which it reports better than we can.</summary>
    public static ConstructorReplayMembers? TryCreate(Type type)
    {
        var contract = type.GetCustomAttributes<MessagePackObjectAttribute>().FirstOrDefault();
        var isDataContract = contract is null && type.GetCustomAttribute<DataContractAttribute>() is not null;
        var allowPrivate = contract?.AllowPrivate == true;
        var candidates = GetCandidates(type, allowPrivate);
        if (contract is null ? !isDataContract : contract.KeyAsPropertyName)
        {
            return new(false, candidates.Select(static info => new Member(info, null, info.Name)).ToArray());
        }

        var members = new List<Member>();
        foreach (var info in candidates)
        {
            var key = isDataContract ? GetDataContractKey(info) : info.GetCustomAttribute<KeyAttribute>(true);
            if (key is null)
            {
                if (isDataContract)
                {
                    continue;
                }

                return null;
            }

            members.Add(new Member(info, key.IntKey, key.StringKey));
        }

        var bindsByPosition = members.Count == 0 || members[0].Position is not null;
        if (members.Any(member => (member.Position is not null) != bindsByPosition))
        {
            return null;
        }

        return new(bindsByPosition, members.OrderBy(static member => member.Position ?? 0).ToArray());
    }

    public bool TryBind(ParameterInfo[] parameters, out MemberInfo[] bound, out bool isAmbiguous)
    {
        bound = new MemberInfo[parameters.Length];
        isAmbiguous = false;
        for (var i = 0; i < parameters.Length; i++)
        {
            var member = _bindsByPosition
                ? i < _members.Length ? _members[i].Info : null
                : FindByName(parameters[i].Name, ref isAmbiguous);
            if (member is null || !parameters[i].ParameterType.IsAssignableFrom(GetMemberType(member)))
            {
                return false;
            }

            bound[i] = member;
        }

        return true;
    }

    private MemberInfo? FindByName(string? name, ref bool isAmbiguous)
    {
        // A matching key wins over a matching member name.
        var matches = _members.Where(member => Matches(member.Name, name)).ToArray();
        if (matches.Length == 0)
        {
            matches = _members.Where(member => Matches(member.Info.Name, name)).ToArray();
        }

        isAmbiguous |= matches.Length > 1;
        return matches.FirstOrDefault().Info;
    }

    private static bool Matches(string? left, string? right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private static MemberInfo[] GetCandidates(Type type, bool allowPrivate)
    {
        var flags = BindingFlags.Public | BindingFlags.Instance;
        if (allowPrivate)
        {
            flags |= BindingFlags.NonPublic;
        }

        var properties = type.GetProperties(flags)
            .Where(property => property.GetIndexParameters().Length == 0 &&
                property.GetGetMethod(allowPrivate) is not null &&
                property.Name != "EqualityContract");
        var fields = type.GetFields(flags)
            .Where(static field => !field.IsDefined(typeof(System.Runtime.CompilerServices.CompilerGeneratedAttribute), true));
        return properties.Concat<MemberInfo>(fields).Where(static member => !IsIgnored(member)).ToArray();
    }

    private static bool IsIgnored(MemberInfo member) =>
        member.IsDefined(typeof(IgnoreMemberAttribute), true) ||
        member.IsDefined(typeof(IgnoreDataMemberAttribute), true) ||
        member.IsDefined(typeof(NonSerializedAttribute), true);

    private static KeyAttribute? GetDataContractKey(MemberInfo member) =>
        member.GetCustomAttribute<DataMemberAttribute>(true) is not { } attribute
            ? null
            : attribute.Order != -1
                ? new KeyAttribute(attribute.Order)
                : new KeyAttribute(attribute.Name ?? member.Name);

    private static Type GetMemberType(MemberInfo member) =>
        member is PropertyInfo property ? property.PropertyType : ((FieldInfo)member).FieldType;

    private readonly struct Member(MemberInfo info, int? position, string? name)
    {
        public MemberInfo Info { get; } = info;

        public int? Position { get; } = position;

        public string? Name { get; } = name;
    }
}
