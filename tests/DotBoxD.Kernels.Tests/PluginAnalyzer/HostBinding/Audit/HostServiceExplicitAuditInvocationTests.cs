using System.Reflection;
using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Policies;
using DotBoxD.Kernels.Sandbox;

namespace DotBoxD.Kernels.Tests.PluginAnalyzer.HostBinding;

/// <summary>
/// A binding invocation that does not flow through the AsyncLocal leaves <see cref="SandboxContext.Audit"/> alone and
/// hands the framework host-service invoker its sink explicitly. That sink must still own the call's terminal audit:
/// a write before the runtime's decision counts as evidence, and a late write after it is suppressed.
/// </summary>
public sealed class HostServiceExplicitAuditInvocationTests
{
    private const string BindingId = "probe.explicit.wait";

    [Fact]
    public void Explicit_invocation_keeps_the_ambient_sink_and_hands_out_its_own()
    {
        var (descriptor, _) = Descriptor();
        var audit = new InMemoryAuditSink();
        var context = CreateContext(descriptor, audit);

        using var invocation = context.BeginBindingAuditInvocation(
            descriptor, context.AuditCheckpoint(descriptor), flowsAmbiently: false);

        Assert.Same(audit, context.Audit);
        Assert.IsType<BindingAuditInvocationSink>(invocation.AuditSink(context));
    }

    [Fact]
    public async Task Audit_written_through_the_handed_sink_is_the_calls_success_evidence()
    {
        var (descriptor, world) = Descriptor();
        var audit = new InMemoryAuditSink();
        var context = CreateContext(descriptor, audit);
        using var invocation = context.BeginBindingAuditInvocation(
            descriptor, context.AuditCheckpoint(descriptor), flowsAmbiently: false);

        var pending = Invoker(descriptor).Invoke(
            context, SandboxValue.FromString("x"), invocation.AuditSink(context), CancellationToken.None);
        world.Release.SetResult(7);
        Assert.Equal(SandboxValue.FromInt32(7), await pending);

        context.EnsureRequiredBindingSuccessAudit(descriptor, invocation);
        var success = Assert.Single(audit.Events);
        Assert.True(success.Success);
        Assert.Equal("entity:x", success.ResourceId);
        Assert.Equal(1, success.SequenceNumber);
    }

    [Fact]
    public async Task Late_completion_after_the_failure_fallback_is_suppressed()
    {
        var (descriptor, world) = Descriptor();
        var audit = new InMemoryAuditSink();
        var context = CreateContext(descriptor, audit);
        ValueTask<SandboxValue> pending;
        using (var invocation = context.BeginBindingAuditInvocation(
                   descriptor, context.AuditCheckpoint(descriptor), flowsAmbiently: false))
        {
            pending = Invoker(descriptor).Invoke(
                context, SandboxValue.FromString("x"), invocation.AuditSink(context), CancellationToken.None);
            Assert.False(pending.IsCompleted);
            context.EnsureRequiredBindingFailureAudit(descriptor, invocation, SandboxErrorCode.Timeout);
        }

        world.Release.SetResult(7);
        await pending;

        var fallback = Assert.Single(audit.Events);
        Assert.False(fallback.Success);
        Assert.Equal(SandboxErrorCode.Timeout, fallback.ErrorCode);
        Assert.Equal("binding failed before emitting audit", fallback.Message);
    }

    private static IExplicitAuditBindingInvoker Invoker(BindingDescriptor descriptor)
        => Assert.IsAssignableFrom<IExplicitAuditBindingInvoker>(descriptor.Invoke.Target);

    private static (BindingDescriptor Descriptor, WaitingWorld World) Descriptor()
    {
        var world = new WaitingWorld();
        var method = typeof(IWaitingWorld).GetMethod(nameof(IWaitingWorld.WaitAsync))!;
        var descriptor = HostServiceBindingFactory.CreateBinding(
            method, method, world, capability: null, method.GetCustomAttribute<HostBindingAttribute>());
        return (descriptor, world);
    }

    private static SandboxContext CreateContext(BindingDescriptor descriptor, IAuditSink audit)
    {
        var limits = new ResourceLimits(
            MaxFuel: 10_000,
            MaxAllocatedBytes: 1_000_000,
            MaxHostCalls: 10,
            MaxWallTime: TimeSpan.FromSeconds(5));
        var policy = SandboxPolicyBuilder.Create().AllowRuntimeAsync().Build() with { ResourceLimits = limits };
        return new SandboxContext(
            SandboxRunId.New(),
            policy,
            new ResourceMeter(limits),
            new BindingRegistryBuilder().Add(descriptor).Build(),
            audit,
            CancellationToken.None,
            moduleHash: "module-hash",
            policyHash: "policy-hash");
    }

    public interface IWaitingWorld
    {
        [HostBinding(BindingId, "probe.explicit.read", SandboxEffect.Cpu | SandboxEffect.HostStateRead)]
        ValueTask<int> WaitAsync(string id);
    }

    private sealed class WaitingWorld : IWaitingWorld
    {
        public TaskCompletionSource<int> Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async ValueTask<int> WaitAsync(string id) => await Release.Task.ConfigureAwait(false);
    }
}
