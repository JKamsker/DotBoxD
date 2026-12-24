using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Policies;
using DotBoxD.Kernels.Runtime;
using DotBoxD.Kernels.Sandbox;

namespace DotBoxD.Kernels.Tests.Compiled.Metering;

/// <summary>A metered read is the charge of its units followed by the plain read, whatever the budget or operands.</summary>
public sealed class MeteredReadTests
{
    private static readonly SandboxValue Record = SandboxValue.FromRecord(
    [
        SandboxValue.FromInt32(7),
        SandboxValue.FromInt64(8),
        SandboxValue.FromDouble(1.5),
        SandboxValue.FromBool(true),
        SandboxValue.FromString("text")
    ]);

    private static readonly SandboxValue List = SandboxValue.FromList(
        [SandboxValue.FromInt32(1), SandboxValue.FromInt32(2), SandboxValue.FromInt32(3)],
        SandboxType.I32);

    private static readonly SandboxValue Scalar = SandboxValue.FromInt32(5);

    private static readonly Dictionary<string, (Read Metered, Read Plain)> Reads = new(StringComparer.Ordinal)
    {
        ["record"] = (
            static (c, v, i, u) => CompiledRuntime.RecordGetMetered(c, v, i, u),
            static (c, v, i, u) => CompiledRuntime.RecordGet(c, v, SandboxValue.FromInt32(i))),
        ["list"] = (
            static (c, v, i, u) => CompiledRuntime.ListGetMetered(c, v, i, u),
            static (c, v, i, u) => CompiledRuntime.ListGet(c, v, SandboxValue.FromInt32(i))),
        ["i32"] = (
            static (c, v, i, u) => CompiledRuntime.RecordGetI32Metered(c, v, i, u),
            static (c, v, i, u) => CompiledRuntime.RecordGetI32Raw(c, v, i)),
        ["i64"] = (
            static (c, v, i, u) => CompiledRuntime.RecordGetI64Metered(c, v, i, u),
            static (c, v, i, u) => CompiledRuntime.RecordGetI64Raw(c, v, i)),
        ["f64"] = (
            static (c, v, i, u) => CompiledRuntime.RecordGetF64Metered(c, v, i, u),
            static (c, v, i, u) => CompiledRuntime.RecordGetF64Raw(c, v, i)),
        ["bool"] = (
            static (c, v, i, u) => CompiledRuntime.RecordGetBoolMetered(c, v, i, u),
            static (c, v, i, u) => CompiledRuntime.RecordGetBoolRaw(c, v, i))
    };

    private delegate object Read(SandboxContext context, SandboxValue value, int index, int units);

    [Theory]
    [InlineData("record")]
    [InlineData("list")]
    [InlineData("i32")]
    [InlineData("i64")]
    [InlineData("f64")]
    [InlineData("bool")]
    public void Metered_read_equals_units_then_read(string name)
    {
        var (metered, plain) = Reads[name];
        foreach (var value in new[] { Record, List, Scalar })
        {
            for (var index = -1; index <= 5; index++)
            {
                for (var fuel = 1; fuel <= 16; fuel++)
                {
                    var expected = Run(fuel, context =>
                    {
                        CompiledRuntime.ChargeFuelUnits(context, 4);
                        return plain(context, value, index, 0);
                    });

                    Assert.Equal(expected, Run(fuel, context => metered(context, value, index, 4)));
                }
            }
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Metered_read_refuses_to_charge_nothing(int units)
    {
        using var context = Context(new ResourceMeter(Limits(100)), CancellationToken.None);

        Assert.Throws<ArgumentOutOfRangeException>(
            () => CompiledRuntime.RecordGetMetered(context, Record, 0, units));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => CompiledRuntime.ListGetMetered(context, List, 0, units));
    }

    [Fact]
    public void Metered_read_observes_cancellation_before_charging()
    {
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        var meter = new ResourceMeter(Limits(100));
        using var context = Context(meter, cancelled.Token);

        Assert.ThrowsAny<OperationCanceledException>(() => CompiledRuntime.RecordGetMetered(context, Record, 0, 3));
        Assert.Equal(0, meter.FuelUsed);
    }

    private static (string Result, long FuelUsed) Run(long fuel, Func<SandboxContext, object> read)
    {
        var meter = new ResourceMeter(Limits(fuel));
        using var context = Context(meter, CancellationToken.None);
        try
        {
            return (read(context).ToString()!, meter.FuelUsed);
        }
        catch (SandboxRuntimeException ex)
        {
            return ($"{ex.Error.Code}: {ex.Error.SafeMessage}", meter.FuelUsed);
        }
    }

    private static ResourceLimits Limits(long fuel) => new(MaxFuel: fuel, MaxWallTime: TimeSpan.FromSeconds(30));

    private static SandboxContext Context(ResourceMeter meter, CancellationToken cancellationToken)
        => new(
            SandboxRunId.New(),
            SandboxPolicyBuilder.Create().Build(),
            meter,
            new BindingRegistryBuilder().Build(),
            new InMemoryAuditSink(),
            cancellationToken);
}
