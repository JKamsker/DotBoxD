using System.Reflection.Emit;
using DotBoxD.Kernels.Sandbox;

namespace DotBoxD.Kernels.Tests.Verifier.Generated.Opcodes;

/// <summary>Every encoding of a constant, argument or local names the same type, and an index out of range is reported.</summary>
public sealed class VerifierOpcodeOperandFormTests
{
    [Theory]
    [InlineData("ldc.i4.m1")]
    [InlineData("ldc.i4.0")]
    [InlineData("ldc.i4.1")]
    [InlineData("ldc.i4.2")]
    [InlineData("ldc.i4.3")]
    [InlineData("ldc.i4.4")]
    [InlineData("ldc.i4.5")]
    [InlineData("ldc.i4.6")]
    [InlineData("ldc.i4.7")]
    [InlineData("ldc.i4.8")]
    [InlineData("ldc.i4.s")]
    [InlineData("ldc.i4")]
    public async Task Integer_constants_push_an_int(string opcode)
    {
        Assert.Empty(await VerifierOpcodeProbe.VerifyAsync(il => StoreConstant(il, opcode, local: 4)));

        var diagnostic = Assert.Single(
            await VerifierOpcodeProbe.VerifyAsync(il => StoreConstant(il, opcode, local: 0)));
        Assert.Equal("V-STACK-TYPE", diagnostic.Code);
        Assert.Contains("found System.Int32", diagnostic.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("ldarg.1", null)]
    [InlineData("ldarg.2", null)]
    [InlineData("ldarg.3", null)]
    [InlineData("ldarg.s", 3)]
    [InlineData("ldarg", 3)]
    [InlineData("ldloc.0", null)]
    [InlineData("ldloc.1", null)]
    [InlineData("ldloc.2", null)]
    [InlineData("ldloc.3", null)]
    [InlineData("ldloc.s", 3)]
    [InlineData("ldloc", 3)]
    public async Task Loads_push_the_declared_type(string opcode, int? index)
    {
        Assert.Empty(await VerifierOpcodeProbe.VerifyAsync(il => LoadAndStore(il, opcode, index, OpCodes.Stloc_0)));

        var diagnostic = Assert.Single(
            await VerifierOpcodeProbe.VerifyAsync(il => LoadAndStore(il, opcode, index, OpCodes.Stloc_S, (byte)4)));
        Assert.Equal("V-STACK-TYPE", diagnostic.Code);
        Assert.Contains($"found {typeof(SandboxValue).FullName}", diagnostic.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("stloc.0", null)]
    [InlineData("stloc.1", null)]
    [InlineData("stloc.2", null)]
    [InlineData("stloc.3", null)]
    [InlineData("stloc.s", 3)]
    [InlineData("stloc", 3)]
    public async Task Stores_take_only_the_declared_type(string opcode, int? index)
    {
        Assert.Empty(await VerifierOpcodeProbe.VerifyAsync(il => Store(il, "value", opcode, index)));

        var diagnostic = Assert.Single(await VerifierOpcodeProbe.VerifyAsync(il => Store(il, "i8", opcode, index)));
        Assert.Equal("V-STACK-TYPE", diagnostic.Code);
    }

    [Theory]
    [InlineData("ldarg.s")]
    [InlineData("ldarg")]
    [InlineData("ldloc.s")]
    [InlineData("ldloc")]
    [InlineData("stloc.s")]
    [InlineData("stloc")]
    public async Task An_index_past_the_last_slot_is_reported(string opcode)
    {
        var stores = opcode.StartsWith("st", StringComparison.Ordinal);
        var diagnostic = Assert.Single(await VerifierOpcodeProbe.VerifyAsync(il =>
        {
            if (stores)
            {
                VerifierOpcodeProbe.Push(il, "value");
            }

            EmitIndexed(il, opcode, 5);
            if (!stores)
            {
                il.Emit(OpCodes.Pop);
            }
        }));

        Assert.Equal("V-OPERAND", diagnostic.Code);
    }

    private static void StoreConstant(ILGenerator il, string name, byte local)
    {
        var opcode = VerifierOpcodeProbe.Named(name);
        if (opcode.OperandType == OperandType.InlineNone)
        {
            il.Emit(opcode);
        }
        else if (opcode.OperandType == OperandType.ShortInlineI)
        {
            il.Emit(opcode, (sbyte)100);
        }
        else
        {
            il.Emit(opcode, 100_000);
        }

        il.Emit(OpCodes.Stloc_S, local);
    }

    private static void LoadAndStore(ILGenerator il, string load, int? index, OpCode store, byte? local = null)
    {
        EmitIndexed(il, load, index);
        if (local is { } slot)
        {
            il.Emit(store, slot);
        }
        else
        {
            il.Emit(store);
        }
    }

    private static void Store(ILGenerator il, string type, string store, int? index)
    {
        VerifierOpcodeProbe.Push(il, type);
        EmitIndexed(il, store, index);
    }

    private static void EmitIndexed(ILGenerator il, string name, int? index)
    {
        var opcode = VerifierOpcodeProbe.Named(name);
        if (index is not { } slot)
        {
            il.Emit(opcode);
        }
        else if (opcode.OperandType == OperandType.ShortInlineVar)
        {
            il.Emit(opcode, (byte)slot);
        }
        else
        {
            il.Emit(opcode, (short)slot);
        }
    }
}
