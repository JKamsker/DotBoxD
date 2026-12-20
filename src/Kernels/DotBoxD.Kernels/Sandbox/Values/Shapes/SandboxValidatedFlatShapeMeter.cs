using DotBoxD.Kernels.Model;

namespace DotBoxD.Kernels.Sandbox.Values;

/// <summary>
/// Measures a record or list whose members are all scalars without the general walk's traversal
/// state (frame stack and cycle set). Host DTO returns are mostly this shape, and every binding
/// call measures its return. Checks run in the general walk's order, so the shape and the first
/// error are identical; anything nested falls back to <see cref="SandboxValidatedValueShapeMeter"/>.
/// </summary>
internal static class SandboxValidatedFlatShapeMeter
{
    // The general walk charges scan fuel on every 64th frame it pops; a collection of n members pops
    // n + 2 (enter, members, exit). Staying below 64 keeps the charged fuel identical without a meter.
    private const int MaxMembers = 61;

    public static bool TryMeasure(
        SandboxValue value,
        SandboxType expectedType,
        ValidationFailure failure,
        ResourceLimits? limits,
        out ValueShape shape)
    {
        switch (value)
        {
            case RecordValue record when IsFlat(record.Fields):
                shape = MeasureRecord(record, expectedType, failure, limits);
                return true;
            case ListValue list when IsFlat(list.Values):
                shape = MeasureList(list, expectedType, failure, limits);
                return true;
            default:
                shape = default;
                return false;
        }
    }

    private static bool IsFlat(IReadOnlyList<SandboxValue> members)
    {
        if (members.Count > MaxMembers)
        {
            return false;
        }

        for (var i = 0; i < members.Count; i++)
        {
            if (members[i] is ListValue or MapValue or RecordValue)
            {
                return false;
            }
        }

        return true;
    }

    private static ValueShape MeasureRecord(
        RecordValue record,
        SandboxType expectedType,
        ValidationFailure failure,
        ResourceLimits? limits)
    {
        var fields = record.Fields;
        if (!expectedType.IsRecord || expectedType.Arguments.Count != fields.Count)
        {
            throw SandboxValidatedValueShapeErrors.Error(failure);
        }

        var shape = AddCollection(fields.Count, limits);
        for (var i = 0; i < fields.Count; i++)
        {
            shape = AddMember(shape, fields[i], expectedType.Arguments[i], limits, failure);
        }

        return shape;
    }

    private static ValueShape MeasureList(
        ListValue list,
        SandboxType expectedType,
        ValidationFailure failure,
        ResourceLimits? limits)
    {
        if (!SandboxValueTypeMatcher.MatchesValidationFrame(list, expectedType))
        {
            throw SandboxValidatedValueShapeErrors.Error(failure);
        }

        var values = list.Values;
        var shape = AddCollection(values.Count, limits);
        for (var i = 0; i < values.Count; i++)
        {
            shape = AddMember(shape, values[i], list.ItemType, limits, failure);
        }

        return shape;
    }

    private static ValueShape AddCollection(int count, ResourceLimits? limits)
    {
        SandboxValidatedValueShapeLimits.EnsureCollectionLimits(count, 0, depth: 1, limits);
        return SandboxValidatedValueShapeLimits.AddCollection(
            new ValueShape(0, 0, 0, 0, 0, 0),
            count,
            count,
            0,
            depth: 1,
            limits);
    }

    private static ValueShape AddMember(
        ValueShape shape,
        SandboxValue member,
        SandboxType expectedType,
        ResourceLimits? limits,
        ValidationFailure failure)
    {
        if (!SandboxValueTypeMatcher.MatchesValidationFrame(member, expectedType))
        {
            throw SandboxValidatedValueShapeErrors.Error(failure);
        }

        SandboxValidatedScalarShapeMeter.RequireScalarInvariants(member, failure);
        return SandboxValidatedValueShapeMeter.TryMeasureTextFrame(shape, member, limits, failure, out var text)
            ? text
            : shape;
    }
}
