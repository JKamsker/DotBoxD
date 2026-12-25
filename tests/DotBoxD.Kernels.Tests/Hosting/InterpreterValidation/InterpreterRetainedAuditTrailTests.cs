using DotBoxD.Hosting;
using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Interpreter;
using DotBoxD.Kernels.Policies;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Plugins.Policies;
using DotBoxD.Plugins.Runtime;

namespace DotBoxD.Kernels.Tests.Hosting;

using static InterpreterSecurityValidationTestSupport;

/// <summary>Real runs whose own audit evidence once made the result check discard the whole trail.</summary>
public sealed class InterpreterRetainedAuditTrailTests
{
    private const string WaitBindingId = "test.wait";
    private const string GatedBindingId = "test.gated";
    private const string GatedCapability = "test.gate";
    private static readonly TimeSpan GrantLifetime = TimeSpan.FromSeconds(2);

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
    public async Task Grant_denied_mid_run_keeps_the_error_and_the_denied_call()
    {
        var expiresAt = DateTimeOffset.UtcNow + GrantLifetime;
        var gated = AuditedBinding(GatedBindingId, reportedCapability: GatedCapability) with
        {
            Effects = SandboxEffect.Cpu | SandboxEffect.HostStateRead,
            RequiredCapability = GatedCapability,
            Safety = BindingSafety.ReadOnlyExternal,
            GrantValidator = static (_, _) => { }
        };
        var policy = SandboxPolicyBuilder.Create()
            .Grant(GatedCapability, new { }, SandboxEffect.HostStateRead)
            .WithFuel(1_000)
            .Build();

        var outcome = await ExecuteAsync(
            Module(Call(WaitBindingId), Call(GatedBindingId)),
            Expiring(policy, GatedCapability, expiresAt),
            configure: builder =>
            {
                builder.AddBinding(WaitUntilExpired(expiresAt));
                builder.AddBinding(gated);
            });

        Assert.False(outcome.Result.Succeeded);
        Assert.Equal(SandboxErrorCode.PermissionDenied, outcome.Result.Error!.Code);
        Assert.Equal(1, outcome.Result.ResourceUsage.HostCalls);
        Assert.Contains(outcome.Result.AuditEvents, e => e.BindingId == WaitBindingId && e.Success);
        var denied = Assert.Single(outcome.Result.AuditEvents, e => e.BindingId == GatedBindingId);
        Assert.False(denied.Success);
        Assert.Equal(SandboxErrorCode.PermissionDenied, denied.ErrorCode);
        Assert.Equal(outcome.Result.AuditEvents, outcome.Observed);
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
        Assert.Equal(
            [true, false],
            outcome.Result.AuditEvents.Where(e => e.BindingId == bindingId).Select(e => e.Success));
        Assert.Equal(outcome.Result.AuditEvents, outcome.Observed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Message_grant_expiring_after_the_call_keeps_the_run_and_its_audit(bool throughWorker)
    {
        var expiresAt = DateTimeOffset.UtcNow + GrantLifetime;
        var policy = SandboxPolicyBuilder.Create()
            .GrantHostMessageWrite(allowedTargets: ["allowed"])
            .WithFuel(1_000)
            .Build();

        var outcome = await ExecuteAsync(
            Module(Call(PluginMessageBindings.SendBindingId, "allowed", "hello"), Call(WaitBindingId)),
            Expiring(policy, PluginMessageBindings.CapabilityId, expiresAt),
            configure: builder =>
            {
                builder.AddPluginMessageBindings(new InMemoryPluginMessageSink());
                builder.AddBinding(WaitUntilExpired(expiresAt));
                builder.UseWorkerClient(new InterpreterWorker(), SandboxWorkerProfile.HardenedOutOfProcess);
            },
            options: Options(throughWorker));

        Assert.True(outcome.Result.Succeeded, outcome.Result.Error?.SafeMessage);
        Assert.Single(outcome.Result.AuditEvents, e => e.Kind == BindingAuditKinds.PluginMessage && e.Success);
    }

    [Fact]
    public async Task File_grant_expiring_after_the_call_keeps_the_run_and_its_audit()
    {
        var root = Directory.CreateTempSubdirectory("dotboxd-audit-");
        var expiresAt = DateTimeOffset.UtcNow + GrantLifetime;
        var policy = SandboxPolicyBuilder.Create()
            .GrantFileWrite(root.FullName, 100, allowCreate: true)
            .AllowRuntimeAsync()
            .WithFuel(1_000)
            .Build();

        var outcome = await ExecuteAsync(
            Module(
                """{ "call": "file.writeText", "args": [{ "path": "a.txt" }, { "string": "ok" }] }""",
                Call(WaitBindingId)),
            Expiring(policy, "file.write", expiresAt),
            configure: builder =>
            {
                builder.AddFileBindings();
                builder.AddBinding(WaitUntilExpired(expiresAt));
            });

        Assert.True(outcome.Result.Succeeded, outcome.Result.Error?.SafeMessage);
        Assert.Equal("ok", await File.ReadAllTextAsync(Path.Combine(root.FullName, "a.txt")));
        Assert.Single(outcome.Result.AuditEvents, e => e.BindingId == "file.writeText" && e.Success);
        root.Delete(recursive: true);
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

    private static BindingDescriptor WaitUntilExpired(DateTimeOffset expiresAt)
    {
        var audited = AuditedBinding(WaitBindingId);
        return audited with
        {
            Invoke = (context, arguments, cancellationToken) =>
            {
                Assert.True(SpinWait.SpinUntil(() => DateTimeOffset.UtcNow > expiresAt, TimeSpan.FromSeconds(15)));
                return audited.Invoke(context, arguments, cancellationToken);
            }
        };
    }

    private static SandboxPolicy Expiring(SandboxPolicy policy, string capabilityId, DateTimeOffset expiresAt)
        => policy with
        {
            Grants = [.. policy.Grants.Select(g => g.Id == capabilityId ? g with { ExpiresAt = expiresAt } : g)],
            ResourceLimits = policy.ResourceLimits with { MaxWallTime = TimeSpan.FromSeconds(20) }
        };

    private static SandboxExecutionOptions Options(bool throughWorker)
        => new()
        {
            Mode = ExecutionMode.Interpreted,
            Isolation = throughWorker ? SandboxIsolation.WorkerProcess : SandboxIsolation.InProcess
        };

    private static string Call(string bindingId, params string[] arguments)
        => $$"""{ "call": "{{bindingId}}", "args": [{{string.Join(", ", arguments.Select(a => $$"""{ "string": "{{a}}" }"""))}}] }""";

    private static string Module(params string[] calls)
        => $$"""
        {
          "id": "interpreter-retained-audit-trail",
          "version": "1.0.0",
          "functions": [
            {
              "id": "main",
              "visibility": "entrypoint",
              "parameters": [],
              "returnType": "Unit",
              "body": [
                {{string.Concat(calls[..^1].Select(call => $$"""{ "op": "expr", "value": {{call}} }, """))}}
                { "op": "return", "value": {{calls[^1]}} }
              ]
            }
          ]
        }
        """;

    private sealed class InterpreterWorker : ISandboxWorkerClient
    {
        public ValueTask<SandboxExecutionResult> ExecuteInWorkerAsync(
            ExecutionPlan plan,
            string entrypoint,
            SandboxValue input,
            SandboxExecutionOptions options,
            CancellationToken cancellationToken = default)
            => new SandboxInterpreter().ExecuteAsync(plan, entrypoint, input, options, cancellationToken);
    }
}
