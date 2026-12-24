namespace DotBoxD.Kernels.Compiler.Emitters.Metering;

using System.Collections.Frozen;
using System.Reflection;
using System.Reflection.Emit;
using static DotBoxD.Kernels.Compiler.IlEmitterPrimitives;

/// <summary>
/// The instructions a fuel charge may move across: they only touch the evaluation stack, locals and a freshly built
/// argument array, never throw in code the compiler emits, and call nothing but the boxing of an integer or Bool.
/// Anything not listed here (arithmetic that can overflow, every other runtime call, branches) keeps its place
/// relative to the charges around it.
/// </summary>
internal static class FuelTransparentInstructions
{
    private static readonly FrozenSet<short> Opcodes = new[]
    {
        OpCodes.Ldarg, OpCodes.Ldarg_S, OpCodes.Ldarg_0, OpCodes.Ldarg_1, OpCodes.Ldarg_2, OpCodes.Ldarg_3,
        OpCodes.Ldloc, OpCodes.Ldloc_S, OpCodes.Ldloc_0, OpCodes.Ldloc_1, OpCodes.Ldloc_2, OpCodes.Ldloc_3,
        OpCodes.Stloc, OpCodes.Stloc_S, OpCodes.Stloc_0, OpCodes.Stloc_1, OpCodes.Stloc_2, OpCodes.Stloc_3,
        OpCodes.Ldc_I4, OpCodes.Ldc_I4_S, OpCodes.Ldc_I4_M1, OpCodes.Ldc_I4_0, OpCodes.Ldc_I4_1, OpCodes.Ldc_I4_2,
        OpCodes.Ldc_I4_3, OpCodes.Ldc_I4_4, OpCodes.Ldc_I4_5, OpCodes.Ldc_I4_6, OpCodes.Ldc_I4_7, OpCodes.Ldc_I4_8,
        OpCodes.Ldc_I8, OpCodes.Ldc_R8, OpCodes.Ldstr, OpCodes.Ldnull, OpCodes.Dup, OpCodes.Pop, OpCodes.Stelem_Ref
    }.Select(static opcode => opcode.Value).ToFrozenSet();

    private static readonly FrozenSet<MethodInfo> Calls = new[]
    {
        Runtime(nameof(Kernels.Runtime.CompiledRuntime.I32)),
        Runtime(nameof(Kernels.Runtime.CompiledRuntime.I64)),
        Runtime(nameof(Kernels.Runtime.CompiledRuntime.Bool))
    }.ToFrozenSet();

    public static bool Contains(OpCode opcode) => Opcodes.Contains(opcode.Value);

    public static bool ContainsCall(OpCode opcode, MethodInfo method)
        => opcode == OpCodes.Call && Calls.Contains(method);
}
