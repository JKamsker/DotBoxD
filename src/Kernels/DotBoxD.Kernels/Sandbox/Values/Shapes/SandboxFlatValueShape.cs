namespace DotBoxD.Kernels.Sandbox.Values;

/// <summary>
/// Measures a record whose fields are all scalars in one loop, with the same shape and frame count as
/// <see cref="SandboxValueShapeMeter.MeasureWithNodes"/>. Such a value is cheaper to measure than to look up or
/// store in <see cref="ValueShapeCache"/>'s weak table, and kernels build one per entity (a result record) and
/// append it to a list. Lists stay on the cached path: an owned list is only invalidated on reuse once it has
/// been cached. Larger records keep the general walk, which checks the deadline every 64 frames.
/// </summary>
internal static class SandboxFlatValueShape
{
    // The general walk visits fields + 2 frames; below 64 it reaches no deadline check.
    private const int MaxMembers = 61;

    public static bool TryMeasure(SandboxValue value, out ShapeInfo info)
    {
        var members = (value as RecordValue)?.Fields;
        if (members is null || members.Count > MaxMembers)
        {
            info = default;
            return false;
        }

        long stringBytes = 0;
        var maxStringLength = 0;
        for (var i = 0; i < members.Count; i++)
        {
            if (!TryAddMember(members[i], ref stringBytes, ref maxStringLength))
            {
                info = default;
                return false;
            }
        }

        var count = members.Count;
        info = new ShapeInfo(
            new ValueShape(
                Elements: count,
                MaxListLength: count,
                MaxMapEntries: 0,
                Depth: 1,
                MaxStringLength: maxStringLength,
                StringBytes: stringBytes),
            Nodes: count + 2);
        return true;
    }

    private static bool TryAddMember(SandboxValue member, ref long stringBytes, ref int maxStringLength)
    {
        ValueShape text;
        switch (member)
        {
            case UnitValue or BoolValue or I32Value or I64Value or F64Value or GuidValue:
                return true;
            case StringValue value:
                text = SandboxLiteralConstraints.TextShape(value.Value);
                break;
            case OpaqueIdValue value:
                text = SandboxLiteralConstraints.TextShape(value.Value);
                break;
            case SandboxPathValue value:
                text = SandboxLiteralConstraints.TextShape(value.Value.RelativePath);
                break;
            case SandboxUriValue value:
                text = SandboxLiteralConstraints.TextShape(value.Value.Value);
                break;
            default:
                return false;
        }

        stringBytes += text.StringBytes;
        maxStringLength = Math.Max(maxStringLength, text.MaxStringLength);
        return true;
    }
}
