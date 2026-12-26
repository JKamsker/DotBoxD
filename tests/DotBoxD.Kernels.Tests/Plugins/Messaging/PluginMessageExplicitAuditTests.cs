using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Policies;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Plugins.Policies;
using DotBoxD.Plugins.Runtime;
using CompiledRuntime = DotBoxD.Kernels.Runtime.CompiledRuntime;

namespace DotBoxD.Kernels.Tests.Plugins.Messaging;

/// <summary>
/// <c>host.message.send</c> writes its audit through the sink the dispatcher hands it. That sink must still own the
/// call's terminal audit, and the recorded events must be the ones the ambient path recorded.
/// </summary>
public sealed class PluginMessageExplicitAuditTests
{
    [Fact]
    public async Task Awaited_send_audits_through_the_handed_sink()
    {
        var messages = new PendingSink();
        var (context, descriptor, audit) = Create(messages);
        using var invocation = context.BeginBindingAuditInvocation(descriptor, flowsAmbiently: false);

        var pending = Send(descriptor, context, invocation);
        Assert.Empty(audit.Events);
        messages.Release.SetResult();
        await pending;

        context.EnsureRequiredBindingSuccessAudit(descriptor, invocation);
        var sent = Assert.Single(audit.Events);
        Assert.True(sent.Success);
        Assert.Equal(BindingAuditKinds.PluginMessage, sent.Kind);
        Assert.Equal("target:player-1", sent.ResourceId);
        Assert.Equal("5", sent.Fields!["messageLength"]);
        Assert.Equal(1, sent.SequenceNumber);
    }

    [Fact]
    public async Task Late_send_completion_after_the_failure_fallback_is_suppressed()
    {
        var messages = new PendingSink();
        var (context, descriptor, audit) = Create(messages);
        ValueTask<SandboxValue> pending;
        using (var invocation = context.BeginBindingAuditInvocation(descriptor, flowsAmbiently: false))
        {
            pending = Send(descriptor, context, invocation);
            context.EnsureRequiredBindingFailureAudit(descriptor, invocation, SandboxErrorCode.Timeout);
        }

        messages.Release.SetResult();
        await pending;

        var fallback = Assert.Single(audit.Events);
        Assert.False(fallback.Success);
        Assert.Equal(SandboxErrorCode.Timeout, fallback.ErrorCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Send_that_outlasts_the_deadline_times_out_without_a_success_audit(bool completeAsynchronously)
    {
        // The call gets no token, so only the deadline check itself can fail it, not the wall-time timer.
        var (context, descriptor, audit) = Create(
            new SlowSink(completeAsynchronously), wallTime: TimeSpan.FromMilliseconds(500));
        using var invocation = context.BeginBindingAuditInvocation(descriptor, flowsAmbiently: false);

        var error = await Assert.ThrowsAsync<SandboxRuntimeException>(
            async () => await Send(descriptor, context, invocation));

        Assert.Equal(SandboxErrorCode.Timeout, error.Error.Code);
        Assert.Empty(audit.Events);
    }

    [Fact]
    public void Custom_audit_sink_receives_every_send()
    {
        var audit = new ForwardingAuditSink();
        var (context, _, _) = Create(new InMemoryPluginMessageSink(), audit);

        SendCompiled(context);
        SendCompiled(context);

        Assert.Equal([1L, 2L], audit.Recorded.Events.Select(e => e.SequenceNumber));
        Assert.All(audit.Recorded.Events, e => Assert.Equal(BindingAuditKinds.PluginMessage, e.Kind));
    }

    internal static void SendCompiled(SandboxContext context)
        => _ = CompiledRuntime.CallBinding2(
            context,
            PluginMessageBindings.SendBindingId,
            SandboxValue.FromString("player-1"),
            SandboxValue.FromString("hello"));

    internal static (SandboxContext Context, BindingDescriptor Descriptor, InMemoryAuditSink Audit) Create(
        IPluginMessageSink messages,
        IAuditSink? customAudit = null,
        TimeSpan? wallTime = null)
    {
        var descriptor = PluginMessageBindings.CreateSend(messages) with { CostModel = BindingCostModel.Fixed(5) };
        var policy = SandboxPolicyBuilder.Create()
            .GrantHostMessageWrite()
            .WithFuel(long.MaxValue)
            .WithMaxHostCalls(int.MaxValue)
            .WithWallTime(wallTime ?? TimeSpan.FromMinutes(5))
            .Build();
        var audit = new InMemoryAuditSink();
        var context = new SandboxContext(
            SandboxRunId.New(),
            policy,
            new ResourceMeter(policy.ResourceLimits),
            new BindingRegistryBuilder().Add(descriptor).Build(),
            customAudit ?? audit,
            CancellationToken.None,
            moduleHash: "module-hash",
            policyHash: "policy-hash");
        return (context, descriptor, audit);
    }

    private static ValueTask<SandboxValue> Send(
        BindingDescriptor descriptor,
        SandboxContext context,
        BindingAuditInvocation invocation)
        => Assert.IsAssignableFrom<IExplicitAuditBindingInvoker>(descriptor.Invoke.Target).Invoke(
            context,
            SandboxValue.FromString("player-1"),
            SandboxValue.FromString("hello"),
            invocation.AuditSink(context),
            CancellationToken.None);

    private sealed class PendingSink : IPluginMessageSink
    {
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public ValueTask SendAsync(string targetId, string message, CancellationToken cancellationToken = default)
            => new(Release.Task);
    }

    private sealed class SlowSink(bool completeAsynchronously) : IPluginMessageSink
    {
        private static readonly TimeSpan Duration = TimeSpan.FromMilliseconds(700);

        public ValueTask SendAsync(string targetId, string message, CancellationToken cancellationToken = default)
        {
            if (completeAsynchronously)
            {
                return new ValueTask(Task.Delay(Duration, CancellationToken.None));
            }

            Thread.Sleep(Duration);
            return ValueTask.CompletedTask;
        }
    }

    private sealed class ForwardingAuditSink : IAuditSink
    {
        public InMemoryAuditSink Recorded { get; } = new();

        public long EventsWritten => Recorded.EventsWritten;

        public void Write(SandboxAuditEvent auditEvent) => Recorded.Write(auditEvent);

        public bool HasBindingAuditSince(
            BindingDescriptor descriptor,
            long checkpoint,
            bool success,
            SandboxErrorCode? expectedErrorCode,
            SandboxRunId runId,
            string moduleHash,
            string policyHash)
            => Recorded.HasBindingAuditSince(
                descriptor, checkpoint, success, expectedErrorCode, runId, moduleHash, policyHash);
    }
}
