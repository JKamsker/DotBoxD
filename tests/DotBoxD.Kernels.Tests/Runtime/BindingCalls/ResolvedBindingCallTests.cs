using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Runtime;
using DotBoxD.Kernels.Sandbox;

namespace DotBoxD.Kernels.Tests.Runtime.BindingCalls;

/// <summary>
/// Compiled calls of a fully resolved binding skip the per-call scopes. These tests pin which bindings qualify and
/// that validation, limits, required audit evidence, pending results and custom audit sinks are treated as before.
/// </summary>
public sealed class ResolvedBindingCallTests
{
    private const string Capability = "test.resolved";
    private const string BindingId = "test.resolved.read";

    [Fact]
    public void Only_a_permanently_admitted_framework_binding_without_string_return_is_resolved()
    {
        var invoker = new Invoker();
        var granted = Policy(Capability);
        var expiring = granted with
        {
            Grants = [granted.Grants[0] with { ExpiresAt = DateTimeOffset.UtcNow.AddDays(1) }]
        };

        Assert.Same(invoker, Slot(granted, Binding(invoker)).ResolvedInvoker);
        Assert.Null(Slot(Policy("test.other"), Binding(invoker)).ResolvedInvoker);
        Assert.Null(Slot(expiring, Binding(invoker)).ResolvedInvoker);
        Assert.Null(Slot(granted, Binding(invoker) with { IsAsync = true }).ResolvedInvoker);
        Assert.Null(Slot(granted, Binding(invoker) with { ReturnType = SandboxType.String }).ResolvedInvoker);
        Assert.Null(Slot(granted, Binding(invoker) with { Invoke = static (_, _, _) => default }).ResolvedInvoker);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Success_is_charged_and_audited_and_later_writes_of_the_call_are_dropped(int arity)
    {
        var invoker = new Invoker();
        var audit = new InMemoryAuditSink();
        var context = Context(Policy(Capability), Binding(invoker, arity), audit);

        Assert.Equal(SandboxValue.FromInt32(7), Call(context, arity));
        invoker.WriteAudit(context);

        Assert.Equal(1, context.Budget.HostCalls);
        Assert.True(Assert.Single(audit.Events).Success);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Wrong_arguments_are_rejected_before_the_call_is_admitted(int arity)
    {
        var invoker = new Invoker();
        var context = Context(Policy(Capability), Binding(invoker, arity), new InMemoryAuditSink());
        var one = SandboxValue.FromInt32(1);
        var text = SandboxValue.FromString("a");

        AssertRejected("count", () => Call(context, 3 - arity));
        AssertRejected("type", () => _ = arity == 1
            ? CompiledRuntime.CallBinding1(context, BindingId, text)
            : CompiledRuntime.CallBinding2(context, BindingId, one, text));

        Assert.Equal(0, invoker.Calls);
        Assert.Equal(0, context.Budget.HostCalls);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Per_binding_limit_stops_the_call_before_the_host_runs(int arity)
    {
        var invoker = new Invoker();
        var context = Context(Policy(Capability), Binding(invoker, arity, maxCalls: 1), new InMemoryAuditSink());
        Call(context, arity);

        var error = Assert.Throws<SandboxRuntimeException>(() => Call(context, arity)).Error;

        Assert.Equal(SandboxErrorCode.QuotaExceeded, error.Code);
        Assert.Equal($"binding call budget exhausted at {BindingId}", error.SafeMessage);
        Assert.Equal(1, invoker.Calls);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Call_that_wrote_no_audit_fails_although_an_earlier_one_did(int arity)
    {
        var invoker = new Invoker();
        var context = Context(Policy(Capability), Binding(invoker, arity), new InMemoryAuditSink());
        Call(context, arity);
        invoker.SkipsAudit = true;

        var error = Assert.Throws<SandboxRuntimeException>(() => Call(context, arity)).Error;

        Assert.Equal(SandboxErrorCode.BindingFailure, error.Code);
        Assert.Equal($"binding '{BindingId}' did not emit a required audit event", error.SafeMessage);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Host_exception_is_audited_and_hidden(int arity)
    {
        var invoker = new Invoker { Failure = new InvalidOperationException("secret detail") };
        var audit = new InMemoryAuditSink();
        var context = Context(Policy(Capability), Binding(invoker, arity), audit);

        var error = Assert.Throws<SandboxRuntimeException>(() => Call(context, arity)).Error;

        Assert.Equal(SandboxErrorCode.BindingFailure, error.Code);
        Assert.Equal($"binding '{BindingId}' failed", error.SafeMessage);
        Assert.Equal(SandboxErrorCode.BindingFailure, Assert.Single(audit.Events).ErrorCode);
    }

    [Fact]
    public void Pending_result_without_the_async_grant_is_refused()
    {
        var invoker = new Invoker { Pending = new TaskCompletionSource<SandboxValue>() };
        var context = Context(Policy(Capability), Binding(invoker), new InMemoryAuditSink());

        var error = Assert.Throws<SandboxRuntimeException>(() => Call(context, 1)).Error;

        Assert.Equal(SandboxErrorCode.BindingFailure, error.Code);
        Assert.Equal("binding returned a pending result; async capability is not granted", error.SafeMessage);
    }

    [Fact]
    public void Cancellation_during_the_audit_write_still_stops_the_call()
    {
        using var cancellation = new CancellationTokenSource();
        var invoker = new Invoker { AfterAudit = cancellation.Cancel };
        var context = Context(Policy(Capability), Binding(invoker), new InMemoryAuditSink(), cancellation.Token);

        Assert.ThrowsAny<OperationCanceledException>(() => Call(context, 1));
    }

    [Fact]
    public void Custom_audit_sink_that_outlasts_the_deadline_times_the_call_out()
    {
        var policy = Policy(Capability);
        policy = policy with { ResourceLimits = policy.ResourceLimits with { MaxWallTime = TimeSpan.FromMilliseconds(100) } };
        var context = Context(policy, Binding(new Invoker()), new SlowSink());

        var error = Assert.Throws<SandboxRuntimeException>(() => Call(context, 1)).Error;

        Assert.Equal(SandboxErrorCode.Timeout, error.Code);
    }

    private static void AssertRejected(string part, Action call)
    {
        var error = Assert.Throws<SandboxRuntimeException>(call).Error;
        Assert.Equal(SandboxErrorCode.ValidationError, error.Code);
        Assert.Equal($"binding '{BindingId}' argument {part} does not match verified plan", error.SafeMessage);
    }

    private static SandboxValue Call(SandboxContext context, int arity)
    {
        var one = SandboxValue.FromInt32(1);
        return arity == 1
            ? CompiledRuntime.CallBinding1(context, BindingId, one)
            : CompiledRuntime.CallBinding2(context, BindingId, one, one);
    }

    private static BindingCallSlot Slot(SandboxPolicy policy, BindingDescriptor descriptor)
        => new(policy, null, descriptor);

    private static SandboxPolicy Policy(string capability)
        => new(
            "resolved-test",
            SandboxEffect.Audit,
            [new CapabilityGrant(capability, new Dictionary<string, string>())],
            new ResourceLimits(MaxFuel: 10_000, MaxHostCalls: 100, MaxWallTime: TimeSpan.FromMinutes(1)));

    private static SandboxContext Context(
        SandboxPolicy policy,
        BindingDescriptor binding,
        IAuditSink audit,
        CancellationToken cancellationToken = default)
        => new(
            SandboxRunId.New(),
            policy,
            new ResourceMeter(policy.ResourceLimits),
            new BindingRegistryBuilder().Add(binding).Build(),
            audit,
            cancellationToken);

    private static BindingDescriptor Binding(Invoker invoker, int arity = 1, int? maxCalls = null)
        => new(
            BindingId,
            SemVersion.One,
            Enumerable.Repeat(SandboxType.I32, arity).ToArray(),
            SandboxType.I32,
            SandboxEffect.Cpu | SandboxEffect.HostStateRead,
            Capability,
            new BindingCostModel(1, MaxCallsPerRun: maxCalls),
            AuditLevel.PerResource,
            BindingSafety.ReadOnlyExternal,
            invoker.InvokeList,
            CompiledBinding.RuntimeStub(typeof(CompiledRuntime).FullName!, nameof(CompiledRuntime.CallBinding)),
            GrantValidator: static (_, _) => { });

    private sealed class Invoker : IExplicitAuditBindingInvoker
    {
        private IAuditSink? _lastAudit;

        public int Calls { get; private set; }
        public bool SkipsAudit { get; set; }
        public Exception? Failure { get; init; }
        public Action? AfterAudit { get; init; }
        public TaskCompletionSource<SandboxValue>? Pending { get; init; }

        public ValueTask<SandboxValue> InvokeList(
            SandboxContext context,
            IReadOnlyList<SandboxValue> args,
            CancellationToken cancellationToken)
            => throw new InvalidOperationException("the explicit-audit entry points must be used");

        public ValueTask<SandboxValue> Invoke(
            SandboxContext context, SandboxValue arg0, IAuditSink audit, CancellationToken cancellationToken)
            => Run(context, audit);

        public ValueTask<SandboxValue> Invoke(
            SandboxContext context,
            SandboxValue arg0,
            SandboxValue arg1,
            IAuditSink audit,
            CancellationToken cancellationToken)
            => Run(context, audit);

        public void WriteAudit(SandboxContext context)
        {
            var started = DateTimeOffset.UtcNow;
            _lastAudit!.Write(new SandboxAuditEvent(context.RunId, "BindingCall", started, true,
                BindingId: BindingId, CapabilityId: Capability, Effect: SandboxEffect.HostStateRead,
                ResourceId: BindingId, Fields: context.BindingAuditFields("test", started)));
        }

        private ValueTask<SandboxValue> Run(SandboxContext context, IAuditSink audit)
        {
            Calls++;
            _lastAudit = audit;
            if (Failure is not null)
            {
                return ValueTask.FromException<SandboxValue>(Failure);
            }

            if (Pending is not null)
            {
                return new ValueTask<SandboxValue>(Pending.Task);
            }

            context.Checkpoint();
            if (!SkipsAudit)
            {
                WriteAudit(context);
            }

            AfterAudit?.Invoke();
            return ValueTask.FromResult(SandboxValue.FromInt32(7));
        }
    }

    private sealed class SlowSink : IAuditSink
    {
        private readonly InMemoryAuditSink _events = new();

        public long EventsWritten => _events.EventsWritten;

        public void Write(SandboxAuditEvent auditEvent)
        {
            _events.Write(auditEvent);
            Thread.Sleep(250);
        }

        public bool HasBindingAuditSince(
            BindingDescriptor descriptor,
            long checkpoint,
            bool success,
            SandboxErrorCode? expectedErrorCode,
            SandboxRunId runId,
            string moduleHash,
            string policyHash)
            => _events.HasBindingAuditSince(
                descriptor, checkpoint, success, expectedErrorCode, runId, moduleHash, policyHash);
    }
}
