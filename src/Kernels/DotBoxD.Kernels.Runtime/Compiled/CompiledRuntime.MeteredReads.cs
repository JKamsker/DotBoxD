using System.Runtime.CompilerServices;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Kernels.Sandbox.Values;

namespace DotBoxD.Kernels.Runtime;

/// <summary>
/// Element reads that also charge the fuel units of the IR nodes evaluated just before them (<c>units</c>, always
/// the last argument and at least one), so a read costs one budget check instead of two. Each behaves exactly like
/// <see cref="ChargeFuelUnits"/> followed by the read of the same name without <c>Metered</c>.
/// </summary>
public static partial class CompiledRuntime
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int RecordGetI32Metered(SandboxContext context, SandboxValue record, int index, int units)
        => RecordGetMetered(context, record, index, units) is I32Value value
            ? value.Value
            : throw InvalidInput("expected I32 value");

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static long RecordGetI64Metered(SandboxContext context, SandboxValue record, int index, int units)
        => RecordGetMetered(context, record, index, units) is I64Value value
            ? value.Value
            : throw InvalidInput("expected I64 value");

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double RecordGetF64Metered(SandboxContext context, SandboxValue record, int index, int units)
        => RecordGetMetered(context, record, index, units) is F64Value value
            ? value.Value
            : throw InvalidInput("expected F64 value");

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool RecordGetBoolMetered(SandboxContext context, SandboxValue record, int index, int units)
        => RecordGetMetered(context, record, index, units) is BoolValue value
            ? value.Value
            : throw InvalidInput("expected Bool value");

    public static SandboxValue RecordGetMetered(SandboxContext context, SandboxValue record, int index, int units)
    {
        if (record is not RecordValue value)
        {
            context.ChargeFuelUnits(units);
            throw InvalidInput("expected record value");
        }

        var fields = value.FieldSpan;
        context.ChargeFuelUnitsAnd(units, (int)SandboxCollectionFuel.Read(fields.Length));
        return (uint)index < (uint)fields.Length
            ? fields[index]
            : throw InvalidInput("record field index is out of range");
    }

    public static SandboxValue ListGetMetered(SandboxContext context, SandboxValue list, int index, int units)
    {
        if (list is not ListValue value)
        {
            context.ChargeFuelUnits(units);
            throw InvalidInput("expected list value");
        }

        var count = value.Count;
        context.ChargeFuelUnitsAnd(units, (int)SandboxCollectionFuel.Read(count));
        return (uint)index < (uint)count
            ? value[index]
            : throw InvalidInput("list index is out of range");
    }
}
