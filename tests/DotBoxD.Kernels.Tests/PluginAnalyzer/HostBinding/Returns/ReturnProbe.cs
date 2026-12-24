using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Policies;
using DotBoxD.Kernels.Sandbox;

namespace DotBoxD.Kernels.Tests.PluginAnalyzer.HostBinding.Returns;

// One host service whose methods return a flat DTO, a flat list and a nested list, plus a hand-written twin of each
// binding: the framework descriptor with its invoker swapped for a delegate that returns a prepared SandboxValue.
internal static class ReturnProbe
{
    public const string DotBinding = "probe.returns.dot";
    public const string IdsBinding = "probe.returns.ids";
    public const string DotsBinding = "probe.returns.dots";
    private const string Capability = "probe.returns.read";
    private const SandboxEffect Effects = SandboxEffect.Cpu | SandboxEffect.Alloc | SandboxEffect.HostStateRead;
    private static readonly SourceSpan Span = new(1, 1);

    public interface IReturnWorld
    {
        [HostBinding(DotBinding, Capability, Effects)]
        ProbeDot GetDot();

        [HostBinding(IdsBinding, Capability, Effects)]
        List<string> GetIds();

        [HostBinding(DotsBinding, Capability, Effects)]
        List<ProbeDot> GetDots();
    }

    public sealed record ProbeDot(string Id, string Label, int X, long Score, bool Alive, double Heat, Guid Tag);

    public static ProbeDot Dot(string id, string label)
        => new(id, label, 4, 9_000_000_000L, true, 1.5, Guid.Parse("6f9619ff-8b86-d011-b42d-00cf4fc964ff"));

    public static SandboxValue DotValue(ProbeDot dot)
        => SandboxValue.FromRecord(
        [
            SandboxValue.FromString(dot.Id), SandboxValue.FromString(dot.Label), SandboxValue.FromInt32(dot.X),
            SandboxValue.FromInt64(dot.Score), SandboxValue.FromBool(dot.Alive), SandboxValue.FromDouble(dot.Heat),
            SandboxValue.FromGuid(dot.Tag)
        ]);

    public static SandboxValue IdsValue(IEnumerable<string> ids)
        => SandboxValue.FromList([.. ids.Select(SandboxValue.FromString)], SandboxType.String);

    public static SandboxValue DotsValue(IEnumerable<ProbeDot> dots)
        => SandboxValue.FromList([.. dots.Select(DotValue)], DotType);

    public static SandboxPolicy Policy(Func<SandboxPolicyBuilder, SandboxPolicyBuilder>? configure = null)
        => (configure ?? (static p => p))(SandboxPolicyBuilder.Create()
                .Grant(Capability, new { }, SandboxEffect.HostStateRead)
                .WithFuel(100_000)
                .WithMaxHostCalls(10)
                .WithWallTime(TimeSpan.FromSeconds(10)))
            .Build();

    public static async Task<(SandboxExecutionResult Framework, SandboxExecutionResult HandWritten)> RunBothAsync<T>(
        string bindingId,
        T worldValue,
        SandboxValue handWrittenValue,
        SandboxPolicy policy,
        ExecutionMode mode)
    {
        var world = new ReturnWorld(worldValue!);
        var framework = FrameworkDescriptor(bindingId, world);
        var handWritten = framework with { Invoke = (context, _, _) => HandWritten(context, framework, handWrittenValue) };

        var frameworkResult = await RunAsync(builder => builder.AddBindingsFrom<IReturnWorld>(world), framework, policy, mode);
        var handWrittenResult = await RunAsync(builder => builder.AddBinding(handWritten), handWritten, policy, mode);
        return (frameworkResult, handWrittenResult);
    }

    private static SandboxType DotType { get; } = SandboxType.Record(
    [
        SandboxType.String, SandboxType.String, SandboxType.I32, SandboxType.I64, SandboxType.Bool, SandboxType.F64,
        SandboxType.Guid
    ]);

    private static BindingDescriptor FrameworkDescriptor(string bindingId, ReturnWorld world)
    {
        var method = typeof(IReturnWorld).GetMethods().Single(m =>
            m.GetCustomAttributes(typeof(HostBindingAttribute), inherit: false)
                .Cast<HostBindingAttribute>()
                .Any(a => a.BindingId == bindingId));
        var binding = (HostBindingAttribute)method.GetCustomAttributes(typeof(HostBindingAttribute), inherit: false)[0];
        return HostServiceBindingFactory.CreateBinding(method, method, world, capability: null, binding);
    }

    // A custom binding audits itself through public API, like the framework invoker does.
    private static ValueTask<SandboxValue> HandWritten(SandboxContext context, BindingDescriptor descriptor, SandboxValue value)
    {
        var startedAt = DateTimeOffset.UtcNow;
        context.Audit.Write(new SandboxAuditEvent(
            context.RunId,
            "BindingCall",
            startedAt,
            true,
            BindingId: descriptor.Id,
            CapabilityId: descriptor.RequiredCapability,
            Effect: descriptor.Effects & SandboxEffect.HostStateRead,
            ResourceId: descriptor.Id,
            Fields: context.BindingAuditFields("custom", startedAt)));
        return ValueTask.FromResult(value);
    }

    private static async Task<SandboxExecutionResult> RunAsync(
        Action<SandboxHostBuilder> addBinding,
        BindingDescriptor descriptor,
        SandboxPolicy policy,
        ExecutionMode mode)
    {
        using var host = SandboxHost.Create(builder =>
        {
            builder.UseInterpreter();
            builder.UseCompilerIfAvailable();
            addBinding(builder);
        });
        var plan = await host.PrepareAsync(Module(descriptor), policy);
        return await host.ExecuteAsync(
            plan,
            "main",
            SandboxValue.Unit,
            new SandboxExecutionOptions { Mode = mode, AllowFallbackToInterpreter = false });
    }

    private static SandboxModule Module(BindingDescriptor descriptor)
        => new(
            "host-binding-return-charging-parity",
            SemVersion.One,
            SemVersion.One,
            [],
            [
                new SandboxFunction(
                    "main",
                    true,
                    [],
                    descriptor.ReturnType,
                    [new ReturnStatement(new CallExpression(descriptor.Id, [], null, Span), Span)])
            ],
            new Dictionary<string, string>(StringComparer.Ordinal));

    private sealed class ReturnWorld(object value) : IReturnWorld
    {
        public ProbeDot GetDot() => (ProbeDot)value;

        public List<string> GetIds() => (List<string>)value;

        public List<ProbeDot> GetDots() => (List<ProbeDot>)value;
    }
}
