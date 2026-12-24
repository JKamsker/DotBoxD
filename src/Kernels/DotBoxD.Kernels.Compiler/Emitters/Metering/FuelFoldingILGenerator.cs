namespace DotBoxD.Kernels.Compiler.Emitters.Metering;

using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.InteropServices;

/// <summary>
/// Merges the one-unit fuel charges emitted per IR node (<see cref="ChargeUnit"/>) into one
/// <c>ChargeFuelUnits</c> call per straight-line stretch. A charge is only carried across instructions that cannot
/// fail and that nothing outside the method can observe (<see cref="FuelTransparentInstructions"/>); every other
/// instruction, branch or label first emits the units collected so far. So the fuel used, and what has happened by
/// the time a charge fails, stay exactly those of the separate charges.
/// </summary>
/// <remarks>
/// The merged charge goes where the last of its units was charged. The instructions after that point are held back
/// until it is known whether another unit follows. The verifier allows 32 instructions between two charges on any
/// path, so the distance to the previous charge is tracked over forward branches; a label that a later branch may
/// still target counts as unbounded, and then only units with no instruction between them are merged.
/// </remarks>
internal sealed class FuelFoldingILGenerator(ILGenerator inner) : ILGenerator
{
    private const int MaxInstructionsBetweenCharges = 32;
    private const int InstructionsBeforeChargeCall = 2;
    private const int InstructionsBeforeUnitsCall = 1;
    private const int UnknownDistance = 1_000;

    private readonly List<Action<ILGenerator>> _afterLastUnit = [];
    private readonly Dictionary<Label, int> _distanceAtBranch = [];
    private int _units;
    private int _distance;
    private bool _reachable = true;

    public override int ILOffset => inner.ILOffset;

    public void ChargeUnit()
    {
        if (_units > 0 && _afterLastUnit.Count > 0 && !FitsAfterHeldBack(InstructionsBeforeChargeCall))
        {
            EmitPendingCharge();
        }

        ReleaseHeldBack();
        _units++;
    }

    /// <summary>
    /// Hands the collected units to a runtime helper that charges them itself, as its last argument, before it does
    /// anything else. False when there are none, or when the helper call would be too far from the previous charge.
    /// </summary>
    public bool TryTakeUnits(out int units)
    {
        units = _units;
        if (units == 0 || !FitsAfterHeldBack(InstructionsBeforeUnitsCall))
        {
            return false;
        }

        _units = 0;
        ReleaseHeldBack();
        return true;
    }

    public override void Emit(OpCode opcode)
        => Append(il => il.Emit(opcode), FuelTransparentInstructions.Contains(opcode), opcode);

    public override void Emit(OpCode opcode, byte arg)
        => Append(il => il.Emit(opcode, arg), FuelTransparentInstructions.Contains(opcode), opcode);

    public override void Emit(OpCode opcode, short arg)
        => Append(il => il.Emit(opcode, arg), FuelTransparentInstructions.Contains(opcode), opcode);

    public override void Emit(OpCode opcode, int arg)
        => Append(il => il.Emit(opcode, arg), FuelTransparentInstructions.Contains(opcode), opcode);

    public override void Emit(OpCode opcode, long arg)
        => Append(il => il.Emit(opcode, arg), FuelTransparentInstructions.Contains(opcode), opcode);

    public override void Emit(OpCode opcode, float arg)
        => Append(il => il.Emit(opcode, arg), FuelTransparentInstructions.Contains(opcode), opcode);

    public override void Emit(OpCode opcode, double arg)
        => Append(il => il.Emit(opcode, arg), FuelTransparentInstructions.Contains(opcode), opcode);

    public override void Emit(OpCode opcode, string str)
        => Append(il => il.Emit(opcode, str), FuelTransparentInstructions.Contains(opcode), opcode);

    public override void Emit(OpCode opcode, LocalBuilder local)
        => Append(il => il.Emit(opcode, local), FuelTransparentInstructions.Contains(opcode), opcode);

    public override void Emit(OpCode opcode, MethodInfo meth)
    {
        Append(il => il.Emit(opcode, meth), FuelTransparentInstructions.ContainsCall(opcode, meth), opcode);
        if (CompiledMeterEmitter.IsMeter(meth))
        {
            _distance = 0;
        }
    }

    public override void Emit(OpCode opcode, Label label)
    {
        Append(il => il.Emit(opcode, label), transparent: false, opcode);
        ref var distance = ref CollectionsMarshal.GetValueRefOrAddDefault(_distanceAtBranch, label, out _);
        distance = Math.Max(distance, _distance);
    }

    public override void MarkLabel(Label loc)
    {
        EmitPendingCharge();
        inner.MarkLabel(loc);
        var branched = _distanceAtBranch.GetValueOrDefault(loc, UnknownDistance);
        _distance = _reachable ? Math.Max(_distance, branched) : branched;
        _reachable = true;
    }

    public override Label DefineLabel() => inner.DefineLabel();

    public override LocalBuilder DeclareLocal(Type localType, bool pinned) => inner.DeclareLocal(localType, pinned);

    // The kernel compiler emits none of these, and the verifier rejects them.
    public override void Emit(OpCode opcode, ConstructorInfo con) => throw NotEmitted(opcode);

    public override void Emit(OpCode opcode, FieldInfo field) => throw NotEmitted(opcode);

    public override void Emit(OpCode opcode, Label[] labels) => throw NotEmitted(opcode);

    public override void Emit(OpCode opcode, SignatureHelper signature) => throw NotEmitted(opcode);

    public override void Emit(OpCode opcode, Type cls) => throw NotEmitted(opcode);

    public override void EmitCall(OpCode opcode, MethodInfo methodInfo, Type[]? optionalParameterTypes)
        => throw NotEmitted(opcode);

    public override void EmitCalli(
        OpCode opcode,
        CallingConventions callingConvention,
        Type? returnType,
        Type[]? parameterTypes,
        Type[]? optionalParameterTypes)
        => throw NotEmitted(opcode);

    public override void EmitCalli(
        OpCode opcode,
        CallingConvention unmanagedCallConv,
        Type? returnType,
        Type[]? parameterTypes)
        => throw NotEmitted(opcode);

    public override void BeginCatchBlock(Type? exceptionType) => throw NotEmitted();

    public override void BeginExceptFilterBlock() => throw NotEmitted();

    public override Label BeginExceptionBlock() => throw NotEmitted();

    public override void BeginFaultBlock() => throw NotEmitted();

    public override void BeginFinallyBlock() => throw NotEmitted();

    public override void BeginScope() => throw NotEmitted();

    public override void EndExceptionBlock() => throw NotEmitted();

    public override void EndScope() => throw NotEmitted();

    public override void UsingNamespace(string usingNamespace) => throw NotEmitted();

    private void Append(Action<ILGenerator> instruction, bool transparent, OpCode opcode)
    {
        if (transparent && _units > 0)
        {
            _afterLastUnit.Add(instruction);
            return;
        }

        EmitPendingCharge();
        instruction(inner);
        _distance++;
        _reachable = opcode.FlowControl is not (FlowControl.Branch or FlowControl.Return or FlowControl.Throw);
    }

    private void EmitPendingCharge()
    {
        if (_units > 0)
        {
            CompiledMeterEmitter.EmitUnits(inner, _units);
            _units = 0;
            _distance = 0;
        }

        ReleaseHeldBack();
    }

    private void ReleaseHeldBack()
    {
        foreach (var instruction in _afterLastUnit)
        {
            instruction(inner);
        }

        _distance += _afterLastUnit.Count;
        _afterLastUnit.Clear();
    }

    private bool FitsAfterHeldBack(int instructions)
        => _distance + _afterLastUnit.Count + instructions <= MaxInstructionsBetweenCharges;

    private static NotSupportedException NotEmitted(OpCode? opcode = null)
        => new($"kernel code does not use {opcode?.Name ?? "scopes or exception blocks"}");
}
