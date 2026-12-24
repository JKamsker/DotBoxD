using System.Reflection;
using System.Reflection.Emit;
using DotBoxD.Kernels.Runtime;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Kernels.Verifier.Generated;

namespace DotBoxD.Kernels.Tests.Verifier.Generated;

/// <summary>A merged charge earns exactly the credit of the units it charges, and no other rule bends for it.</summary>
public sealed class VerifierFuelUnitsTests
{
    [Fact]
    public async Task Merged_units_cover_as_many_work_calls()
        => AssertAccepted(await VerifyAsync(static il =>
        {
            ChargeFuel(il, 1);
            ChargeUnits(il, 2);
            EmitWork(il, 3);
        }));

    [Fact]
    public async Task Work_beyond_the_merged_units_is_rejected()
        => AssertRejected(
            await VerifyAsync(static il =>
            {
                ChargeFuel(il, 1);
                ChargeUnits(il, 2);
                EmitWork(il, 4);
            }),
            "meter each runtime work call");

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public async Task A_merged_charge_of_nothing_is_rejected(int units)
        => AssertRejected(
            await VerifyAsync(il =>
            {
                ChargeFuel(il, 1);
                ChargeUnits(il, units);
            }),
            "positive meter amount");

    [Fact]
    public async Task A_merged_charge_does_not_replace_the_function_entry_charge()
        => AssertRejected(await VerifyAsync(static il => ChargeUnits(il, 3)), "must charge fuel");

    [Theory]
    [InlineData(14, true)]
    [InlineData(17, false)]
    public async Task A_long_stretch_after_a_merged_charge_is_rejected(int pairs, bool accepted)
    {
        var result = await VerifyAsync(il =>
        {
            ChargeFuel(il, 1);
            ChargeUnits(il, 100);
            for (var i = 0; i < pairs; i++)
            {
                il.Emit(OpCodes.Ldc_I4_1);
                il.Emit(OpCodes.Pop);
            }

            ChargeFuel(il, 1);
        });

        if (accepted)
        {
            AssertAccepted(result);
        }
        else
        {
            AssertRejected(result, "long instruction sequences");
        }
    }

    [Theory]
    [InlineData(nameof(CompiledRuntime.RecordGetMetered))]
    [InlineData(nameof(CompiledRuntime.RecordGetI32Metered))]
    [InlineData(nameof(CompiledRuntime.RecordGetI64Metered))]
    [InlineData(nameof(CompiledRuntime.RecordGetF64Metered))]
    [InlineData(nameof(CompiledRuntime.RecordGetBoolMetered))]
    [InlineData(nameof(CompiledRuntime.ListGetMetered))]
    public async Task A_metered_read_follows_the_rules_of_a_merged_charge(string read)
    {
        AssertAccepted(await VerifyAsync(il => ChargeReadAndWork(il, read, entryFuel: 1, units: 2, work: 3)));
        AssertRejected(
            await VerifyAsync(il => ChargeReadAndWork(il, read, entryFuel: 1, units: 2, work: 4)),
            "meter each runtime work call");
        AssertRejected(
            await VerifyAsync(il => ChargeReadAndWork(il, read, entryFuel: 1, units: 0, work: 0)),
            "positive meter amount");
        AssertRejected(
            await VerifyAsync(il => ChargeReadAndWork(il, read, entryFuel: 0, units: 2, work: 0)),
            "must charge fuel");
    }

    [Fact]
    public async Task A_metered_read_with_computed_units_is_rejected()
        => AssertRejected(
            await VerifyAsync(static il =>
            {
                ChargeFuel(il, 1);
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(OpCodes.Ldarg_1);
                il.Emit(OpCodes.Ldc_I4_0);
                il.Emit(OpCodes.Ldarg_1);
                il.Emit(OpCodes.Call, Runtime(nameof(CompiledRuntime.AsI32)));
                il.Emit(OpCodes.Call, Runtime(nameof(CompiledRuntime.RecordGetMetered)));
                il.Emit(OpCodes.Pop);
            }),
            "positive meter amount");

    private static void ChargeReadAndWork(ILGenerator il, string read, int entryFuel, int units, int work)
    {
        if (entryFuel > 0)
        {
            ChargeFuel(il, entryFuel);
        }

        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldarg_1);
        il.Emit(OpCodes.Ldc_I4_0);
        il.Emit(OpCodes.Ldc_I4, units);
        il.Emit(OpCodes.Call, Runtime(read));
        il.Emit(OpCodes.Pop);
        EmitWork(il, work);
    }

    private static void AssertAccepted(VerificationResult result)
        => Assert.True(result.Succeeded, string.Join(Environment.NewLine, result.Diagnostics.Select(d => d.Message)));

    private static void AssertRejected(VerificationResult result, string message)
    {
        Assert.False(result.Succeeded);
        Assert.Contains(result.Diagnostics, d =>
            d.Code == "V-COMPILED-SHAPE" && d.Message.Contains(message, StringComparison.Ordinal));
    }

    private static ValueTask<VerificationResult> VerifyAsync(Action<ILGenerator> body)
        => VerifierTestHelpers.VerifyAsync(VerifierTestHelpers.BuildGeneratedAssembly(type =>
        {
            Type[] parameters = [typeof(SandboxContext), typeof(SandboxValue)];
            var function = type.DefineMethod(
                "Fn_0",
                MethodAttributes.Private | MethodAttributes.Static,
                typeof(SandboxValue),
                parameters);
            var il = function.GetILGenerator();
            CallWithContext(il, nameof(CompiledRuntime.EnterCall));
            body(il);
            CallWithContext(il, nameof(CompiledRuntime.ExitCall));
            il.Emit(OpCodes.Ldarg_1);
            il.Emit(OpCodes.Ret);

            var execute = type.DefineMethod(
                "Execute",
                MethodAttributes.Public | MethodAttributes.Static,
                typeof(SandboxValue),
                parameters).GetILGenerator();
            execute.Emit(OpCodes.Ldarg_1);
            execute.Emit(OpCodes.Ldc_I4_0);
            execute.Emit(OpCodes.Call, Runtime(nameof(CompiledRuntime.ValidateEntrypointInput)));
            execute.Emit(OpCodes.Ldarg_0);
            execute.Emit(OpCodes.Ldarg_1);
            execute.Emit(OpCodes.Call, function);
            execute.Emit(OpCodes.Ret);
        }));

    private static void EmitWork(ILGenerator il, int calls)
    {
        il.Emit(OpCodes.Ldarg_1);
        for (var i = 0; i < calls; i++)
        {
            il.Emit(OpCodes.Call, Runtime(nameof(CompiledRuntime.Neg)));
        }

        il.Emit(OpCodes.Pop);
    }

    private static void ChargeFuel(ILGenerator il, int amount) => Charge(il, nameof(CompiledRuntime.ChargeFuel), amount);

    private static void ChargeUnits(ILGenerator il, int units) => Charge(il, nameof(CompiledRuntime.ChargeFuelUnits), units);

    private static void Charge(ILGenerator il, string method, int amount)
    {
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldc_I4, amount);
        il.Emit(OpCodes.Call, Runtime(method));
    }

    private static void CallWithContext(ILGenerator il, string method)
    {
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Call, Runtime(method));
    }

    private static MethodInfo Runtime(string name) => typeof(CompiledRuntime).GetMethod(name)!;
}
