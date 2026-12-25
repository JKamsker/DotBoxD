using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Plugins.Runtime.Input;

namespace DotBoxD.Kernels.Tests.Plugins.Runtime.AdapterValidation;

[Collection(AllocationMeasurementCollection.Name)]
[Trait(AllocationMeasurementCollection.TraitName, AllocationMeasurementCollection.TraitValue)]
public sealed class PluginEventAdapterValidationAllocationTests
{
    private static readonly Parameter[] Parameters =
    [
        new("e_TargetId", SandboxType.String),
        new("e_Amount", SandboxType.I32)
    ];

    [Fact]
    public void Matching_values_are_validated_without_allocating()
    {
        SandboxValue[] values = [SandboxValue.FromString("player-1"), SandboxValue.FromInt32(1_234)];
        _ = Measure(values);

        var minimum = long.MaxValue;
        for (var sample = 0; sample < 5; sample++)
        {
            minimum = Math.Min(minimum, Measure(values));
        }

        Assert.Equal(0, minimum);
    }

    [Fact]
    public void Mismatched_value_keeps_the_full_message()
    {
        SandboxValue[] values = [SandboxValue.FromString("player-1"), SandboxValue.FromString("wrong")];

        var ex = Assert.Throws<SandboxValidationException>(
            () => PluginEventAdapterValueValidator.ValidateCopiedValues(Parameters, 2, values, 0));

        Assert.Equal(
            $"Plugin event adapter output for parameter 'e_Amount' at index 1 does not match adapter parameter type '{SandboxType.I32}'.",
            Assert.Single(ex.Diagnostics).Message);
    }

    private static long Measure(SandboxValue[] values)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1_000; i++)
        {
            PluginEventAdapterValueValidator.ValidateCopiedValues(Parameters, 2, values, 0);
        }

        return GC.GetAllocatedBytesForCurrentThread() - before;
    }
}
