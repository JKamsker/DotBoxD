namespace DotBoxD.Kernels.Compiler.Emitters.Records;

using System.Collections.Frozen;
using System.Reflection;
using System.Reflection.Emit;
using DotBoxD.Kernels;
using DotBoxD.Kernels.Compiler.Emitters.Metering;
using static DotBoxD.Kernels.Compiler.IlEmitterPrimitives;

/// <summary>
/// Emits <c>record.get</c> and <c>list.get</c>. The fuel of the operands is usually still uncharged when the read is
/// reached, so it is handed to a read that charges it together with its own fuel. When something between the
/// operands and the read already forced that charge out, the ordinary read is called.
/// </summary>
internal static class ElementReadEmitter
{
    private static readonly FrozenSet<MethodInfo> MeteredReads = new[]
    {
        Runtime(nameof(Kernels.Runtime.CompiledRuntime.RecordGetMetered)),
        Runtime(nameof(Kernels.Runtime.CompiledRuntime.RecordGetI32Metered)),
        Runtime(nameof(Kernels.Runtime.CompiledRuntime.RecordGetI64Metered)),
        Runtime(nameof(Kernels.Runtime.CompiledRuntime.RecordGetF64Metered)),
        Runtime(nameof(Kernels.Runtime.CompiledRuntime.RecordGetBoolMetered)),
        Runtime(nameof(Kernels.Runtime.CompiledRuntime.ListGetMetered))
    }.ToFrozenSet();

    public static bool IsMeteredRead(MethodInfo method) => MeteredReads.Contains(method);

    public static bool TryEmit(CallExpression call, ILGenerator il, Action<Expression, StackKind> emitAs)
    {
        var (metered, plain) = call.Name switch
        {
            "record.get" => (
                nameof(Kernels.Runtime.CompiledRuntime.RecordGetMetered),
                nameof(Kernels.Runtime.CompiledRuntime.RecordGet)),
            "list.get" => (
                nameof(Kernels.Runtime.CompiledRuntime.ListGetMetered),
                nameof(Kernels.Runtime.CompiledRuntime.ListGet)),
            _ => default
        };
        if (metered is null)
        {
            return false;
        }

        EmitOperands(call, il, emitAs);
        if (!TryEmitMetered(il, metered))
        {
            il.Emit(OpCodes.Call, Runtime(nameof(Kernels.Runtime.CompiledRuntime.I32)));
            il.Emit(OpCodes.Call, Runtime(plain));
        }

        return true;
    }

    /// <summary>Leaves the context, the boxed record or list and the raw index on the stack.</summary>
    public static void EmitOperands(CallExpression call, ILGenerator il, Action<Expression, StackKind> emitAs)
    {
        il.Emit(OpCodes.Ldarg_0);
        emitAs(call.Arguments[0], StackKind.Boxed);
        emitAs(call.Arguments[1], StackKind.I32);
    }

    /// <summary>Calls the read that charges the pending units, unless there are none to hand to it.</summary>
    public static bool TryEmitMetered(ILGenerator il, string meteredRead)
    {
        if (il is not FuelFoldingILGenerator folding || !folding.TryTakeUnits(out var units))
        {
            return false;
        }

        EmitInt32(il, units);
        il.Emit(OpCodes.Call, Runtime(meteredRead));
        return true;
    }
}
