using System.Runtime.CompilerServices;
using DotBoxD.Kernels.Sandbox;

namespace DotBoxD.Kernels.Runtime;

/// <summary>
/// Typed <c>record.get</c> reads for compiled code. The compiler emits these only when the record's static type
/// says the field is a scalar, so the field is read straight onto the evaluation stack instead of being returned
/// as a <see cref="SandboxValue"/> and unboxed (or kept boxed through every arithmetic step). Charges and checks
/// are the same as <see cref="RecordGet"/>: the read fuel first, then the index range check.
/// </summary>
public static partial class CompiledRuntime
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int RecordGetI32Raw(SandboxContext context, SandboxValue record, int index)
        => RecordField(context, record, index) is I32Value value
            ? value.Value
            : throw InvalidInput("expected I32 value");

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static long RecordGetI64Raw(SandboxContext context, SandboxValue record, int index)
        => RecordField(context, record, index) is I64Value value
            ? value.Value
            : throw InvalidInput("expected I64 value");

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double RecordGetF64Raw(SandboxContext context, SandboxValue record, int index)
        => RecordField(context, record, index) is F64Value value
            ? value.Value
            : throw InvalidInput("expected F64 value");

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool RecordGetBoolRaw(SandboxContext context, SandboxValue record, int index)
        => RecordField(context, record, index) is BoolValue value
            ? value.Value
            : throw InvalidInput("expected Bool value");

    private static SandboxValue RecordField(SandboxContext context, SandboxValue record, int index)
    {
        var fields = AsRecordReadOnly(record).FieldSpan;
        context.ChargeFuel(SandboxCollectionFuel.Read(fields.Length));
        if ((uint)index >= (uint)fields.Length)
        {
            throw InvalidInput("record field index is out of range");
        }

        return fields[index];
    }
}
