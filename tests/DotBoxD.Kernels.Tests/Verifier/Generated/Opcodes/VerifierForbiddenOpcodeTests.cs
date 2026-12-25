using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.InteropServices;

namespace DotBoxD.Kernels.Tests.Verifier.Generated.Opcodes;

/// <summary>
/// Every opcode outside the allow-list is reported once and nothing after it is misread: its operand is skipped at its
/// real size, so the operand's bytes cannot hide or invent instructions. The list is written out here on purpose: an
/// opcode that starts being allowed must be added to it deliberately.
/// </summary>
public sealed class VerifierForbiddenOpcodeTests
{
    private static readonly HashSet<string> Allowed =
    [
        "nop", "ret", "pop", "dup", "call", "ldnull", "ldstr", "stelem.ref",
        "ldarg.0", "ldarg.1", "ldarg.2", "ldarg.3", "ldarg.s", "ldarg",
        "ldloc.0", "ldloc.1", "ldloc.2", "ldloc.3", "ldloc.s", "ldloc",
        "stloc.0", "stloc.1", "stloc.2", "stloc.3", "stloc.s", "stloc",
        "ldc.i4.m1", "ldc.i4.0", "ldc.i4.1", "ldc.i4.2", "ldc.i4.3", "ldc.i4.4", "ldc.i4.5", "ldc.i4.6",
        "ldc.i4.7", "ldc.i4.8", "ldc.i4.s", "ldc.i4", "ldc.i8", "ldc.r8",
        "br", "br.s", "brtrue", "brtrue.s", "brfalse", "brfalse.s", "beq", "beq.s", "bne.un", "bne.un.s",
        "blt", "blt.s", "bgt", "bgt.s", "ble", "ble.s", "bge", "bge.s",
        "add", "sub", "mul", "div", "rem", "neg", "and", "or", "xor", "not", "ceq", "clt", "cgt",
        "conv.i8", "conv.r8"
    ];

    public static TheoryData<string> ForbiddenOpcodes =>
        new(VerifierOpcodeProbe.Defined
            .Where(opcode => opcode.OpCodeType != OpCodeType.Nternal && !Allowed.Contains(opcode.Name!))
            .Select(opcode => opcode.Name!));

    [Theory]
    [MemberData(nameof(ForbiddenOpcodes))]
    public async Task Forbidden_opcodes_are_reported_and_their_operand_is_skipped(string name)
    {
        var diagnostics = await VerifierOpcodeProbe.VerifyAsync(il => Emit(il, VerifierOpcodeProbe.Named(name)));

        Assert.Single(diagnostics, d => d.Code == "V-OPCODE");
        Assert.DoesNotContain(diagnostics, d => d.Code is "V-IL-FORMAT" or "V-OPERAND" or "V-CONTROL-FLOW");
    }

    private static void Emit(ILGenerator il, OpCode opcode)
    {
        switch (opcode.OperandType)
        {
            case OperandType.InlineNone:
                il.Emit(opcode);
                break;
            case OperandType.ShortInlineI:
            case OperandType.ShortInlineVar:
                il.Emit(opcode, (byte)1);
                break;
            case OperandType.InlineVar:
                il.Emit(opcode, (short)1);
                break;
            case OperandType.ShortInlineR:
                il.Emit(opcode, 1f);
                break;
            case OperandType.InlineField:
                il.Emit(opcode, typeof(string).GetField(nameof(string.Empty))!);
                break;
            case OperandType.InlineMethod when opcode == OpCodes.Newobj:
                il.Emit(opcode, typeof(object).GetConstructor(Type.EmptyTypes)!);
                break;
            case OperandType.InlineMethod:
                il.Emit(opcode, typeof(object).GetMethod(nameof(ToString))!);
                break;
            case OperandType.InlineSig:
                il.EmitCalli(opcode, CallingConvention.StdCall, typeof(void), Type.EmptyTypes);
                break;
            case OperandType.InlineBrTarget:
            case OperandType.ShortInlineBrTarget:
            case OperandType.InlineSwitch:
                EmitBranch(il, opcode);
                break;
            default:
                il.Emit(opcode, typeof(int));
                break;
        }
    }

    private static void EmitBranch(ILGenerator il, OpCode opcode)
    {
        var target = il.DefineLabel();
        if (opcode.OperandType == OperandType.InlineSwitch)
        {
            il.Emit(opcode, [target, target]);
        }
        else
        {
            il.Emit(opcode, target);
        }

        il.Emit(OpCodes.Nop);
        il.MarkLabel(target);
    }
}
