using System.Reflection.Emit;

namespace DotBoxD.Kernels.Tests.Verifier.Generated.Opcodes;

/// <summary>Every allowed opcode that consumes operands takes the right stack types and reports the wrong ones.</summary>
public sealed class VerifierOpcodeOperandTypeTests
{
    [Theory]
    [InlineData("add")]
    [InlineData("sub")]
    [InlineData("mul")]
    [InlineData("div")]
    [InlineData("rem")]
    [InlineData("and")]
    [InlineData("or")]
    [InlineData("xor")]
    public async Task Binary_operators_take_two_numbers_of_one_type(string opcode)
    {
        await AssertAcceptedAsync(opcode, result: true, ["i4", "i4"], ["i8", "i8"], ["r8", "r8"]);
        await AssertRejectedAsync(opcode, result: true, ["i4", "i8"], ["value", "value"], ["r8", "null"]);
    }

    [Theory]
    [InlineData("neg")]
    [InlineData("not")]
    public async Task Unary_operators_take_a_number(string opcode)
    {
        await AssertAcceptedAsync(opcode, result: true, ["i4"], ["i8"], ["r8"]);
        await AssertRejectedAsync(opcode, result: true, ["value"], ["null"]);
    }

    [Theory]
    [InlineData("ceq")]
    [InlineData("clt")]
    [InlineData("cgt")]
    public async Task Comparisons_take_comparable_operands(string opcode)
    {
        await AssertAcceptedAsync(opcode, result: true, ["i4", "i4"], ["value", "value"], ["value", "null"], ["null", "value"]);
        await AssertRejectedAsync(opcode, result: true, ["i4", "i8"], ["null", "i4"], ["i4", "null"], ["null", "null"]);
    }

    [Theory]
    [InlineData("beq")]
    [InlineData("beq.s")]
    [InlineData("bne.un")]
    [InlineData("bne.un.s")]
    [InlineData("blt")]
    [InlineData("blt.s")]
    [InlineData("bgt")]
    [InlineData("bgt.s")]
    [InlineData("ble")]
    [InlineData("ble.s")]
    [InlineData("bge")]
    [InlineData("bge.s")]
    public async Task Comparing_branches_take_comparable_operands(string opcode)
    {
        await AssertAcceptedAsync(opcode, result: false, ["i4", "i4"], ["r8", "r8"], ["value", "null"]);
        await AssertRejectedAsync(opcode, result: false, ["i4", "i8"], ["value", "i4"]);
    }

    [Theory]
    [InlineData("brtrue")]
    [InlineData("brtrue.s")]
    [InlineData("brfalse")]
    [InlineData("brfalse.s")]
    public async Task Conditional_branches_take_a_condition(string opcode)
    {
        await AssertAcceptedAsync(opcode, result: false, ["i4"], ["i8"], ["null"], ["value"]);
        await AssertRejectedAsync(opcode, result: false, ["r8"]);
    }

    [Fact]
    public async Task Conversions_take_only_the_numbers_they_widen()
    {
        await AssertAcceptedAsync("conv.i8", result: true, ["i4"]);
        await AssertRejectedAsync("conv.i8", result: true, ["i8"], ["r8"], ["null"], ["value"]);
        await AssertAcceptedAsync("conv.r8", result: true, ["i4"], ["i8"]);
        await AssertRejectedAsync("conv.r8", result: true, ["r8"], ["null"], ["value"]);
    }

    private static async Task AssertAcceptedAsync(string opcode, bool result, params string[][] operandLists)
    {
        foreach (var operands in operandLists)
        {
            Assert.Empty(await VerifierOpcodeProbe.VerifyAsync(il => Emit(il, opcode, operands, result)));
        }
    }

    private static async Task AssertRejectedAsync(string opcode, bool result, params string[][] operandLists)
    {
        foreach (var operands in operandLists)
        {
            var diagnostics = await VerifierOpcodeProbe.VerifyAsync(il => Emit(il, opcode, operands, result));
            Assert.Equal("V-STACK-TYPE", Assert.Single(diagnostics).Code);
        }
    }

    private static void Emit(ILGenerator il, string name, string[] operands, bool result)
    {
        foreach (var operand in operands)
        {
            VerifierOpcodeProbe.Push(il, operand);
        }

        var opcode = VerifierOpcodeProbe.Named(name);
        if (result)
        {
            il.Emit(opcode);
            il.Emit(OpCodes.Pop);
            return;
        }

        var target = il.DefineLabel();
        il.Emit(opcode, target);
        il.Emit(OpCodes.Nop);
        il.MarkLabel(target);
    }
}
