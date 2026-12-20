using DotBoxD.Kernels.Sandbox;

namespace DotBoxD.Kernels.Compiler.Emitters.Records;

using System.Reflection.Emit;
using DotBoxD.Kernels;
using static DotBoxD.Kernels.Compiler.IlEmitterPrimitives;

/// <summary>
/// Emits <c>record.get</c> as a typed field read when the record's static type is known and the consumer wants the
/// scalar unboxed. It charges the same expression fuel, in the same order, as the boxed path it replaces: the call
/// node, the record operand, the index operand, then the runtime read charge.
/// </summary>
internal static class RecordFieldReadEmitter
{
    public static bool TryEmit(
        Expression expression,
        StackKind want,
        LocalStackKindPlanner stackPlan,
        ILGenerator il,
        Action<Expression, StackKind> emitAs,
        bool chargeExpressionFuel)
    {
        if (expression is not CallExpression { Name: "record.get", Arguments.Count: 2 } call ||
            stackPlan.Infer(call) is not { } fieldType ||
            ReadMethod(fieldType, want) is not { } method)
        {
            return false;
        }

        if (chargeExpressionFuel)
        {
            CompiledMeterEmitter.Fuel(il, 1);
        }

        il.Emit(OpCodes.Ldarg_0);
        emitAs(call.Arguments[0], StackKind.Boxed);
        emitAs(call.Arguments[1], StackKind.I32);
        il.Emit(OpCodes.Call, Runtime(method));
        return true;
    }

    private static string? ReadMethod(SandboxType fieldType, StackKind want)
        => (fieldType.Name, want) switch
        {
            ("I32", StackKind.I32) => nameof(Kernels.Runtime.CompiledRuntime.RecordGetI32Raw),
            ("I64", StackKind.I64) => nameof(Kernels.Runtime.CompiledRuntime.RecordGetI64Raw),
            ("F64", StackKind.F64) => nameof(Kernels.Runtime.CompiledRuntime.RecordGetF64Raw),
            ("Bool", StackKind.Bool) => nameof(Kernels.Runtime.CompiledRuntime.RecordGetBoolRaw),
            _ => null
        };
}
