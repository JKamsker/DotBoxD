using System.Diagnostics;
using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Policies;
using DotBoxD.Kernels.Sandbox;

namespace DotBoxD.Kernels.Benchmarks.Validation;

/// <summary>
/// Times <see cref="SandboxContext.ChargeBindingReturn(BindingDescriptor, SandboxValue)"/> for the flat returns host DTO bindings produce: a record of
/// scalars and text (a DotArena dot) and a short list of ids. Every binding call pays this once.
/// </summary>
internal static class FlatBindingReturnProbe
{
    private const int Warmup = 200_000;
    private const int Iterations = 2_000_000;
    private const int Rounds = 5;

    private static readonly SandboxType DotType = SandboxType.Record(
    [
        SandboxType.String, SandboxType.I32, SandboxType.I32, SandboxType.Bool,
        SandboxType.Bool, SandboxType.Bool, SandboxType.Bool
    ]);

    private static readonly SandboxType IdsType = SandboxType.List(SandboxType.String);

    public static void Run()
    {
        var dot = SandboxValue.FromRecord(
        [
            SandboxValue.FromString("dot-17"), SandboxValue.FromInt32(119), SandboxValue.FromInt32(3),
            SandboxValue.FromBool(true), SandboxValue.FromBool(false), SandboxValue.FromBool(true),
            SandboxValue.FromBool(false)
        ]);
        var ids = SandboxValue.FromList(
            [
                SandboxValue.FromString("dot-1"), SandboxValue.FromString("dot-2"),
                SandboxValue.FromString("dot-3"), SandboxValue.FromString("dot-4")
            ],
            SandboxType.String);

        Write("ChargeReturn record(7)", Best(Descriptor(DotType), dot));
        Write("ChargeReturn list(4)", Best(Descriptor(IdsType), ids));
    }

    private static double Best(BindingDescriptor descriptor, SandboxValue value)
    {
        var context = CreateContext();
        _ = Measure(context, descriptor, value, Warmup);
        var best = double.MaxValue;
        for (var round = 0; round < Rounds; round++)
        {
            best = Math.Min(best, Measure(context, descriptor, value, Iterations));
        }

        return best;
    }

    private static double Measure(SandboxContext context, BindingDescriptor descriptor, SandboxValue value, int iterations)
    {
        var sw = Stopwatch.StartNew();
        for (var i = 0; i < iterations; i++)
        {
            _ = context.ChargeBindingReturn(descriptor, value);
        }

        sw.Stop();
        return sw.Elapsed.TotalMilliseconds * 1_000_000 / iterations;
    }

    private static SandboxContext CreateContext()
    {
        var limits = new ResourceLimits(
            MaxFuel: long.MaxValue,
            MaxAllocatedBytes: long.MaxValue,
            MaxTotalCollectionElements: long.MaxValue,
            MaxTotalStringBytes: long.MaxValue);
        var policy = SandboxPolicyBuilder.Create().Build() with { ResourceLimits = limits };
        return new SandboxContext(
            SandboxRunId.New(),
            policy,
            new ResourceMeter(limits),
            new BindingRegistryBuilder().Build(),
            new InMemoryAuditSink(),
            CancellationToken.None);
    }

    private static BindingDescriptor Descriptor(SandboxType returnType)
        => new(
            "probe.return",
            SemVersion.One,
            [],
            returnType,
            SandboxEffect.Cpu,
            null,
            BindingCostModel.Fixed(1),
            AuditLevel.None,
            BindingSafety.PureHostFacade,
            static (_, _, _) => ValueTask.FromResult(SandboxValue.Unit),
            CompiledBinding.RuntimeStub("Probe", "Probe"));

    private static void Write(string name, double nanoseconds)
        => Console.WriteLine($"{name,-24} {nanoseconds,8:N1} ns/op (best of {Rounds} x {Iterations:N0})");
}
