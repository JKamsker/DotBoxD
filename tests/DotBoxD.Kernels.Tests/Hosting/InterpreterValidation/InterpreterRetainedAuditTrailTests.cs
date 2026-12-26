using DotBoxD.Hosting;
using DotBoxD.Hosting.Worker;
using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Policies;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Plugins.Policies;
using DotBoxD.Plugins.Runtime;

namespace DotBoxD.Kernels.Tests.Hosting;

using static InterpreterSecurityValidationTestSupport;
using static RetainedAuditTrailTestSupport;

/// <summary>Real runs whose own audit evidence once made the result check discard the whole trail.</summary>
public sealed class InterpreterRetainedAuditTrailTests
{
    private const string WaitBindingId = "test.wait";
    private const string GatedBindingId = "test.gated";
    private const string WithheldMessage = "execution failed; error text withheld";

    [Theory]
    [InlineData("token:x", "token:[redacted]", false)]
    [InlineData("token:x", "token:[redacted]", true)]
    [InlineData("token:x pwd=y", "token:[redacted] pwd=[redacted]", false)]
    [InlineData("a://u:p@h bearer z", "a://[redacted]@h bearer [redacted]", false)]
    public async Task Message_that_redaction_lengthens_keeps_the_run_and_its_audit(
        string message,
        string recorded,
        bool throughWorker)
    {
        var outcome = await ExecuteAsync(
            Module(Call(PluginMessageBindings.SendBindingId, "allowed", message)),
            SandboxPolicyBuilder.Create()
                .GrantHostMessageWrite(allowedTargets: ["allowed"], maxMessageLength: message.Length)
                .WithFuel(1_000)
                .Build(),
            configure: builder =>
            {
                builder.AddPluginMessageBindings(new InMemoryPluginMessageSink());
                builder.UseWorkerClient(new InterpreterWorker(), SandboxWorkerProfile.HardenedOutOfProcess);
            },
            options: Options(throughWorker));

        Assert.True(outcome.Result.Succeeded, outcome.Result.Error?.SafeMessage);
        var audit = Assert.Single(outcome.Result.AuditEvents, e => e.Kind == BindingAuditKinds.PluginMessage);
        Assert.Equal(recorded, audit.Message);
    }

    [Fact]
    public async Task Error_text_naming_a_secret_like_binding_keeps_the_error_code_and_the_audit()
    {
        const string bindingId = "test.token.read";
        var audited = AuditedBinding(bindingId);
        var calls = 0;
        var binding = audited with
        {
            Invoke = (context, arguments, cancellationToken) => ++calls == 1
                ? audited.Invoke(context, arguments, cancellationToken)
                : throw new InvalidOperationException("host failure")
        };

        var outcome = await ExecuteAsync(
            DoubleBindingModule(bindingId),
            Policy(),
            configure: builder => builder.AddBinding(binding));

        Assert.False(outcome.Result.Succeeded);
        Assert.Equal(SandboxErrorCode.BindingFailure, outcome.Result.Error!.Code);
        Assert.Equal(WithheldMessage, outcome.Result.Error.SafeMessage);
        Assert.Equal(
            [true, false],
            outcome.Result.AuditEvents.Where(e => e.BindingId == bindingId).Select(e => e.Success));
        Assert.Equal(outcome.Result.AuditEvents, outcome.Observed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Call_refused_by_the_host_call_budget_keeps_the_error_and_the_audit(bool throughWorker)
    {
        // The refused call is counted, but its base fuel is never charged.
        var expensive = AuditedBinding(GatedBindingId) with { CostModel = new BindingCostModel(BaseFuel: 300) };

        var outcome = await ExecuteAsync(
            Module(Call(WaitBindingId), Call(GatedBindingId)),
            SandboxPolicyBuilder.Create().WithFuel(1_000).WithMaxHostCalls(1).Build(),
            configure: builder =>
            {
                builder.AddBinding(AuditedBinding(WaitBindingId));
                builder.AddBinding(expensive);
                builder.UseWorkerClient(new InterpreterWorker(), SandboxWorkerProfile.HardenedOutOfProcess);
            },
            options: Options(throughWorker));

        Assert.Equal(SandboxErrorCode.QuotaExceeded, outcome.Result.Error!.Code);
        Assert.Contains(outcome.Result.AuditEvents, e => e.BindingId == WaitBindingId && e.Success);
        Assert.Contains(outcome.Result.AuditEvents, e => e.BindingId == GatedBindingId && !e.Success);
    }

    [Theory]
    [InlineData("log.info", false)]
    [InlineData("log.info", true)]
    [InlineData(PluginMessageBindings.SendBindingId, false)]
    [InlineData(PluginMessageBindings.SendBindingId, true)]
    public async Task Refused_call_to_a_binding_with_its_own_audit_kind_stays_in_the_trail(
        string bindingId,
        bool throughWorker)
    {
        var call = bindingId == "log.info" ? Call(bindingId, "hello") : Call(bindingId, "allowed", "hello");
        var outcome = await ExecuteAsync(
            Module(call, call),
            SandboxPolicyBuilder.Create()
                .GrantLogging()
                .GrantHostMessageWrite()
                .WithFuel(1_000)
                .WithMaxLogEvents(10)
                .WithMaxHostCalls(1)
                .Build(),
            configure: builder =>
            {
                builder.AddLogBindings();
                builder.AddPluginMessageBindings(new InMemoryPluginMessageSink());
                builder.UseWorkerClient(new InterpreterWorker(), SandboxWorkerProfile.HardenedOutOfProcess);
            },
            options: Options(throughWorker));

        Assert.Equal(SandboxErrorCode.QuotaExceeded, outcome.Result.Error!.Code);
        Assert.Equal(
            [true, false],
            outcome.Result.AuditEvents.Where(e => e.BindingId == bindingId).Select(e => e.Success));
    }

    [Fact]
    public async Task Denied_run_that_hides_an_earlier_call_is_still_rejected()
    {
        var denying = AuditedBinding(GatedBindingId) with
        {
            Invoke = (_, _, _) => throw new SandboxRuntimeException(
                new SandboxError(SandboxErrorCode.PermissionDenied, "denied"))
        };
        var interpreter = new TransformingInterpreter((_, result) =>
            ReplaceFirstAudit(
                result,
                e => e.Kind == "RunSummary",
                e => e with { Fields = WithField(e.Fields!, "hostCalls", "0") }) with
            {
                ResourceUsage = result.ResourceUsage with { HostCalls = 0 }
            });

        var outcome = await ExecuteAsync(
            Module(Call(WaitBindingId), Call(GatedBindingId)),
            Policy(),
            interpreter,
            builder =>
            {
                builder.AddBinding(AuditedBinding(WaitBindingId));
                builder.AddBinding(denying);
            });

        AssertRejectedWithoutPublication(outcome);
    }

    [Theory]
    [InlineData(SandboxErrorCode.Cancelled, true)]
    [InlineData(SandboxErrorCode.BindingFailure, false)]
    public async Task Only_a_cancelled_last_call_may_lack_its_base_fuel(SandboxErrorCode errorCode, bool accepted)
    {
        // The runtime counts a call and then checks for cancellation before it charges the base fuel. That window is too
        // short to hit in a test, so the charge is taken out of the finished result instead.
        const int baseFuel = 300;
        var failing = AuditedBinding(GatedBindingId) with
        {
            CostModel = new BindingCostModel(baseFuel),
            Invoke = (_, _, _) => throw new SandboxRuntimeException(new SandboxError(errorCode, "stopped"))
        };
        var withoutBaseFuel = new TransformingInterpreter((_, result) =>
        {
            var fuel = result.ResourceUsage.FuelUsed - baseFuel;
            return ReplaceFirstAudit(
                result,
                e => e.Kind == "RunSummary",
                e => e with { Fields = WithField(e.Fields!, "fuelUsed", $"{fuel}") }) with
            {
                ResourceUsage = result.ResourceUsage with { FuelUsed = fuel }
            };
        });

        var outcome = await ExecuteAsync(
            Module(Call(GatedBindingId)),
            Policy(),
            withoutBaseFuel,
            builder => builder.AddBinding(failing));

        Assert.Equal(accepted ? errorCode : SandboxErrorCode.HostFailure, outcome.Result.Error!.Code);
        Assert.Equal(accepted, outcome.Result.AuditEvents.Any(e => e.BindingId == GatedBindingId));
    }

    [Theory]
    [InlineData("host failed", "trace-1", true, true)]
    [InlineData("the token expired", "trace-1", false, true)]
    [InlineData("host failed", "token-1", true, false)]
    [InlineData(null, null, false, true)]
    public void Only_unsafe_error_text_is_withheld(string? message, string? diagnosticId, bool keepsMessage, bool keepsId)
    {
        var error = new SandboxError(SandboxErrorCode.NotFound, message ?? new string('x', 1_025), diagnosticId);

        var published = WorkerEnvelopeValidators.WithSafeText(error);

        Assert.Equal(SandboxErrorCode.NotFound, published.Code);
        Assert.Equal(keepsMessage ? error.SafeMessage : WithheldMessage, published.SafeMessage);
        Assert.Equal(keepsId ? diagnosticId : null, published.DiagnosticId);
        Assert.True(WorkerEnvelopeValidators.ErrorMatches(published));
    }
}
