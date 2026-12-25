using System.Reflection.Emit;
using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Runtime;

namespace DotBoxD.Kernels.Compiler.Emitters.Loops;

using static Compiler.IlEmitterPrimitives;

internal static class F64LoopFastPathEmitter
{
    private const int LoopFuel = 5;

    public static bool TryEmit(
        ForRangeStatement range,
        ILGenerator il,
        LocalStackKindPlanner stackPlan,
        IBindingCatalog bindings,
        IReadOnlySet<string> nonNegativeF64Locals,
        Func<string, (LocalBuilder Local, StackKind Kind)> declare,
        out string? nonNegativeTarget)
    {
        nonNegativeTarget = null;
        if (stackPlan.LocalKind(range.LocalName) != StackKind.I32 ||
            !RawForRangeEmitter.CanEmitBound(range.Start, stackPlan) ||
            !RawForRangeEmitter.CanEmitBound(range.End, stackPlan) ||
            range.Body.Count != 1 ||
            range.Body[0] is not AssignmentStatement assignment ||
            stackPlan.LocalKind(assignment.Name) != StackKind.F64 ||
            !RawF64ExpressionPlan.TryCreate(assignment.Value, assignment.Name, stackPlan, bindings, nonNegativeF64Locals, out var expression))
        {
            return false;
        }

        // An empty range leaves the target at its prior value, so the loop only proves it non-negative
        // when it already was before the loop and every iteration assigns a non-negative value.
        nonNegativeTarget = expression.PreservesNonNegative && nonNegativeF64Locals.Contains(assignment.Name)
            ? assignment.Name
            : null;
        EmitLoop(range, il, declare, assignment.Name, expression);
        return true;
    }

    private static void EmitLoop(
        ForRangeStatement range,
        ILGenerator il,
        Func<string, (LocalBuilder Local, StackKind Kind)> declare,
        string target,
        RawF64ExpressionPlan expression)
    {
        var index = il.DeclareLocal(typeof(int));
        var end = il.DeclareLocal(typeof(int));
        RawForRangeEmitter.EmitBound(range.Start, il, declare);
        il.Emit(OpCodes.Stloc, index);
        RawForRangeEmitter.EmitBound(range.End, il, declare);
        il.Emit(OpCodes.Stloc, end);

        var finish = il.DefineLabel();
        il.Emit(OpCodes.Ldloc, index);
        il.Emit(OpCodes.Ldloc, end);
        il.Emit(OpCodes.Bge, finish);
        if (expression.BindingCallCount == 0)
        {
            EmitLoopBody(index, end, range.LocalName, target, expression, il, declare, chargeBinding: false);
            il.MarkLabel(finish);
            return;
        }

        var iterations = il.DeclareLocal(typeof(int));
        var fallback = il.DefineLabel();
        il.Emit(OpCodes.Ldloc, end);
        il.Emit(OpCodes.Ldloc, index);
        il.Emit(OpCodes.Sub);
        il.Emit(OpCodes.Stloc, iterations);
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldstr, expression.BindingId);
        il.Emit(OpCodes.Ldloc, iterations);
        EmitInt32(il, expression.BindingCallCount);
        il.Emit(OpCodes.Call, Runtime(nameof(CompiledRuntime.CanBulkChargeBindingCallsScaled)));
        il.Emit(OpCodes.Brfalse, fallback);
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldstr, expression.BindingId);
        il.Emit(OpCodes.Ldloc, iterations);
        EmitInt32(il, expression.BindingCallCount);
        il.Emit(OpCodes.Call, Runtime(nameof(CompiledRuntime.ChargeBindingCallsScaled)));
        EmitLoopBody(index, end, range.LocalName, target, expression, il, declare, chargeBinding: false);
        il.Emit(OpCodes.Br, finish);

        il.MarkLabel(fallback);
        EmitLoopBody(index, end, range.LocalName, target, expression, il, declare, chargeBinding: true);
        il.MarkLabel(finish);
    }

    // The caller has already proven the range non-empty, so the bound is tested after each iteration. That also puts the
    // loop meter right after the bulk charge instead of leaving an unmetered path past the loop.
    private static void EmitLoopBody(
        LocalBuilder index,
        LocalBuilder end,
        string loopLocal,
        string target,
        RawF64ExpressionPlan expression,
        ILGenerator il,
        Func<string, (LocalBuilder Local, StackKind Kind)> declare,
        bool chargeBinding)
    {
        var loop = il.DefineLabel();
        il.MarkLabel(loop);
        CompiledMeterEmitter.LoopIteration(il, LoopFuel + 1 + expression.FuelCost);
        if (chargeBinding)
        {
            for (var i = 0; i < expression.BindingCallCount; i++)
            {
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(OpCodes.Ldstr, expression.BindingId);
                il.Emit(OpCodes.Call, Runtime(nameof(Kernels.Runtime.CompiledRuntime.ChargeBindingCall)));
            }
        }

        il.Emit(OpCodes.Ldloc, index);
        il.Emit(OpCodes.Stloc, declare(loopLocal).Local);
        expression.Emit(il, declare);
        il.Emit(OpCodes.Stloc, declare(target).Local);
        il.Emit(OpCodes.Ldloc, index);
        EmitInt32(il, 1);
        il.Emit(OpCodes.Add);
        il.Emit(OpCodes.Stloc, index);
        il.Emit(OpCodes.Ldloc, index);
        il.Emit(OpCodes.Ldloc, end);
        il.Emit(OpCodes.Blt, loop);
    }
}
