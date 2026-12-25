using System.Reflection;
using System.Reflection.Emit;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Kernels.Verifier.Generated;

namespace DotBoxD.Kernels.Tests.Verifier.Generated.Opcodes;

/// <summary>
/// Verifies one instruction sequence in a helper method with five arguments and five locals (an int each at index 4), so
/// every short, numbered and long operand form is in range. Only diagnostics about the instructions themselves are kept;
/// the probe method deliberately ignores the metering shape.
/// </summary>
internal static class VerifierOpcodeProbe
{
    private static readonly HashSet<string> InstructionCodes =
        ["V-OPCODE", "V-OPERAND", "V-STACK", "V-STACK-TYPE", "V-IL-FORMAT", "V-CONTROL-FLOW"];

    private static readonly Dictionary<string, OpCode> ByName = typeof(OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(field => (OpCode)field.GetValue(null)!)
        .Where(opcode => opcode.Name is not null)
        .ToDictionary(opcode => opcode.Name!, StringComparer.Ordinal);

    public static IEnumerable<OpCode> Defined => ByName.Values;

    public static OpCode Named(string name) => ByName[name];

    public static async Task<VerificationDiagnostic[]> VerifyAsync(Action<ILGenerator> emit)
    {
        var result = await VerifierTestHelpers.VerifyAsync(VerifierTestHelpers.BuildGeneratedAssembly(type =>
        {
            VerifierTestHelpers.DefineValidExecute(type);
            var value = typeof(SandboxValue);
            var il = type.DefineMethod(
                "Fn_1",
                MethodAttributes.Private | MethodAttributes.Static,
                value,
                [typeof(SandboxContext), value, value, value, typeof(int)]).GetILGenerator();
            for (var i = 0; i < 4; i++)
            {
                il.DeclareLocal(value);
            }

            il.DeclareLocal(typeof(int));
            emit(il);
            il.Emit(OpCodes.Ldarg_1);
            il.Emit(OpCodes.Ret);
        }));
        return result.Diagnostics.Where(d => InstructionCodes.Contains(d.Code)).ToArray();
    }

    /// <summary>Pushes one value of the named stack type.</summary>
    public static void Push(ILGenerator il, string type)
    {
        switch (type)
        {
            case "i4":
                il.Emit(OpCodes.Ldc_I4_1);
                break;
            case "i8":
                il.Emit(OpCodes.Ldc_I8, 1L);
                break;
            case "r8":
                il.Emit(OpCodes.Ldc_R8, 1.0);
                break;
            case "null":
                il.Emit(OpCodes.Ldnull);
                break;
            case "value":
                il.Emit(OpCodes.Ldarg_1);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(type), type, null);
        }
    }
}
