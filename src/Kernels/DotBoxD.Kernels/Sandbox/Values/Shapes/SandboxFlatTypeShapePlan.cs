using System.Runtime.CompilerServices;
using DotBoxD.Kernels.Model;

namespace DotBoxD.Kernels.Sandbox.Values;

/// <summary>
/// The validated measurement of one expected type, prepared once per <see cref="SandboxType"/> instance. Every
/// binding return is measured against its descriptor's long-lived return type, and host DTO returns are mostly a
/// record of scalars or a list of scalars. For such a type the plan knows each member's exact value class, so it
/// validates a member with one class check instead of <see cref="SandboxValueTypeMatcher"/>'s name comparisons and
/// the scalar meter's dispatch, and it sums text without re-checking each limit.
/// <para>
/// <see cref="TryMeasureFlat"/> only answers the clean case: a value whose every member has the expected class and
/// invariant and whose shape is within every limit. Anything else (a mismatch, a non-finite F64, a limit breach, an
/// empty list) returns <see langword="false"/> and the caller runs the unchanged general path, which raises the
/// same error it always did. For the clean case the general path reaches <see cref="SandboxValidatedFlatShapeMeter"/>
/// and computes the same shape: every per-member and cumulative limit it checks is monotonic, so all of them pass
/// exactly when the final shape is within the limits, and at most 61 members charge no scan fuel.
/// </para>
/// </summary>
internal sealed class SandboxFlatTypeShapePlan
{
    // Same bound as SandboxValidatedFlatShapeMeter: larger values reach the general walk's scan-fuel charge.
    private const int MaxMembers = 61;

    private static readonly ConditionalWeakTable<SandboxType, SandboxFlatTypeShapePlan> Plans = new();

    private readonly ScalarKind[]? _recordFields;
    private readonly SandboxType? _listItemType;
    private readonly ScalarKind _listItemKind;

    private SandboxFlatTypeShapePlan(bool isKnown, ScalarKind[]? recordFields, SandboxType? listItemType, ScalarKind listItemKind)
    {
        IsKnown = isKnown;
        _recordFields = recordFields;
        _listItemType = listItemType;
        _listItemKind = listItemKind;
    }

    private enum ScalarKind : byte
    {
        None,
        Bool,
        I32,
        I64,
        F64,
        Guid,
        String
    }

    /// <summary>Whether <see cref="SandboxTypeRules.IsKnownCached"/> accepts the type.</summary>
    public bool IsKnown { get; }

    /// <summary>
    /// The plan for <paramref name="type"/>, keyed by reference: a <see cref="SandboxType"/> cannot change once
    /// initialized (a <c>with</c> copy is a new reference), so a cached plan cannot go stale.
    /// </summary>
    public static SandboxFlatTypeShapePlan For(SandboxType type) => Plans.GetValue(type, Create);

    public bool TryMeasureFlat(SandboxValue value, ResourceLimits? limits, out ValueShape shape)
    {
        var text = default(TextAccumulator);
        var count = value switch
        {
            RecordValue record when _recordFields is { } fields =>
                TryAddRecord(record.Fields, fields, ref text) ? fields.Length : 0,
            ListValue list when _listItemType is { } itemType => TryAddList(list, itemType, ref text) ? list.Count : 0,
            _ => 0
        };
        shape = new ValueShape(count, count, 0, 1, text.MaxLength, text.Bytes);
        return count > 0 && WithinLimits(shape, limits);
    }

    private static SandboxFlatTypeShapePlan Create(SandboxType type)
    {
        if (!SandboxTypeRules.IsKnownCached(type))
        {
            return new SandboxFlatTypeShapePlan(isKnown: false, null, null, ScalarKind.None);
        }

        if (type.IsRecord && type.Arguments.Count <= MaxMembers && TryKinds(type.Arguments, out var fields))
        {
            return new SandboxFlatTypeShapePlan(isKnown: true, fields, null, ScalarKind.None);
        }

        if (type.Name == "List" && type.Arguments.Count == 1 && KindOf(type.Arguments[0]) is var item and not ScalarKind.None)
        {
            return new SandboxFlatTypeShapePlan(isKnown: true, null, type.Arguments[0], item);
        }

        return new SandboxFlatTypeShapePlan(isKnown: true, null, null, ScalarKind.None);
    }

    private static bool TryKinds(IReadOnlyList<SandboxType> types, out ScalarKind[] kinds)
    {
        kinds = new ScalarKind[types.Count];
        for (var i = 0; i < kinds.Length; i++)
        {
            kinds[i] = KindOf(types[i]);
            if (kinds[i] == ScalarKind.None)
            {
                return false;
            }
        }

        return true;
    }

    private static ScalarKind KindOf(SandboxType type)
        => type.Arguments.Count != 0
            ? ScalarKind.None
            : type.Name switch
            {
                "Bool" => ScalarKind.Bool,
                "I32" => ScalarKind.I32,
                "I64" => ScalarKind.I64,
                "F64" => ScalarKind.F64,
                "Guid" => ScalarKind.Guid,
                "String" => ScalarKind.String,
                _ => ScalarKind.None
            };

    private static bool TryAddRecord(IReadOnlyList<SandboxValue> members, ScalarKind[] kinds, ref TextAccumulator text)
    {
        if (members.Count != kinds.Length)
        {
            return false;
        }

        for (var i = 0; i < kinds.Length; i++)
        {
            if (!TryAddMember(members[i], kinds[i], ref text))
            {
                return false;
            }
        }

        return true;
    }

    private bool TryAddList(ListValue list, SandboxType itemType, ref TextAccumulator text)
    {
        var count = list.Count;
        if (count is 0 or > MaxMembers ||
            !(ReferenceEquals(list.ItemType, itemType) || itemType.Equals(list.ItemType)))
        {
            return false;
        }

        for (var i = 0; i < count; i++)
        {
            if (!TryAddMember(list[i], _listItemKind, ref text))
            {
                return false;
            }
        }

        return true;
    }

    private static bool TryAddMember(SandboxValue member, ScalarKind kind, ref TextAccumulator text)
        => kind switch
        {
            ScalarKind.Bool => member is BoolValue,
            ScalarKind.I32 => member is I32Value,
            ScalarKind.I64 => member is I64Value,
            ScalarKind.F64 => member is F64Value number && double.IsFinite(number.Value),
            ScalarKind.Guid => member is GuidValue,
            ScalarKind.String => member is StringValue { Value: { } value } && text.Add(value.Length),
            _ => false
        };

    private static bool WithinLimits(ValueShape shape, ResourceLimits? limits)
        => limits is null ||
           (shape.MaxListLength <= limits.MaxListLength &&
            limits.MaxMapEntries >= 0 &&
            shape.Depth <= limits.MaxCollectionDepth &&
            shape.Elements <= limits.MaxTotalCollectionElements &&
            shape.MaxStringLength <= limits.MaxStringLength &&
            shape.StringBytes <= limits.MaxTotalStringBytes);

    private struct TextAccumulator
    {
        public int MaxLength;
        public long Bytes;

        // Returns true so a string member's class check and its measurement read as one condition.
        public bool Add(int length)
        {
            MaxLength = Math.Max(MaxLength, length);
            // At most 61 strings of at most int.MaxValue chars: the sum cannot overflow a long.
            Bytes += SandboxLiteralConstraints.StringByteCount(length);
            return true;
        }
    }
}
