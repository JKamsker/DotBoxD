namespace DotBoxD.Kernels.Compiler.Emitters;

using System.Reflection;
using System.Reflection.Emit;
using DotBoxD.Kernels.Compiler.Emitters.Metering;
using DotBoxD.Kernels.Compiler.Emitters.Records;
using static DotBoxD.Kernels.Compiler.IlEmitterPrimitives;

internal static class CompiledMeterEmitter
{
    /// <summary>Charges the fuel of the IR just reached. One-unit charges may be merged with their neighbours.</summary>
    public static void Fuel(ILGenerator il, int amount)
    {
        if (amount == 1 && il is FuelFoldingILGenerator folding)
        {
            folding.ChargeUnit();
            return;
        }

        UnfoldedFuel(il, amount);
    }

    /// <summary>
    /// Charges in place. A function's first charge stays on its own: the verifier wants fuel charged before any
    /// runtime work, and a merged charge may end up inside the first runtime helper call.
    /// </summary>
    public static void UnfoldedFuel(ILGenerator il, int amount)
        => EmitCharge(il, amount, nameof(Kernels.Runtime.CompiledRuntime.ChargeFuel));

    /// <summary>Emits <paramref name="units"/> merged one-unit charges.</summary>
    public static void EmitUnits(ILGenerator il, int units)
        => EmitCharge(
            il,
            units,
            units == 1
                ? nameof(Kernels.Runtime.CompiledRuntime.ChargeFuel)
                : nameof(Kernels.Runtime.CompiledRuntime.ChargeFuelUnits));

    /// <summary>
    /// Whether a call to <paramref name="method"/> ends a stretch of unmetered instructions. The verifier accepts a
    /// few more helpers as meters; leaving them out only makes charges closer together.
    /// </summary>
    public static bool IsMeter(MethodInfo method)
        => method == Runtime(nameof(Kernels.Runtime.CompiledRuntime.ChargeFuel)) ||
           method == Runtime(nameof(Kernels.Runtime.CompiledRuntime.ChargeFuelUnits)) ||
           method == Runtime(nameof(Kernels.Runtime.CompiledRuntime.ChargeLoopIteration)) ||
           ElementReadEmitter.IsMeteredRead(method);

    private static void EmitCharge(ILGenerator il, int amount, string runtimeMethod)
    {
        il.Emit(OpCodes.Ldarg_0);
        EmitInt32(il, amount);
        il.Emit(OpCodes.Call, Runtime(runtimeMethod));
    }

    public static void LoopIteration(ILGenerator il, int fuelAmount)
    {
        il.Emit(OpCodes.Ldarg_0);
        EmitInt32(il, fuelAmount);
        il.Emit(OpCodes.Call, Runtime(nameof(Kernels.Runtime.CompiledRuntime.ChargeLoopIteration)));
    }

    public static void EnterCall(ILGenerator il)
    {
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Call, Runtime(nameof(Kernels.Runtime.CompiledRuntime.EnterCall)));
    }

    public static void ExitCall(ILGenerator il)
    {
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Call, Runtime(nameof(Kernels.Runtime.CompiledRuntime.ExitCall)));
    }
}
