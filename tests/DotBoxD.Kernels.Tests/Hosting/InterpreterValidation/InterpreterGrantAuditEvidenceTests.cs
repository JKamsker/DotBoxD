using DotBoxD.Hosting;
using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Policies;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Plugins.Policies;
using DotBoxD.Plugins.Runtime;

namespace DotBoxD.Kernels.Tests.Hosting;

using static InterpreterSecurityValidationTestSupport;
using static RetainedAuditTrailTestSupport;

/// <summary>Grants that expire during a run, against the audit evidence of the calls they authorized.</summary>
public sealed class InterpreterGrantAuditEvidenceTests
{
    private const string WaitBindingId = "test.wait";
    private const string GatedBindingId = "test.gated";
    private const string GatedCapability = "test.gate";
    private static readonly TimeSpan GrantLifetime = TimeSpan.FromSeconds(2);

    [Fact]
    public async Task Grant_denied_mid_run_keeps_the_error_and_the_denied_call()
    {
        var expiresAt = DateTimeOffset.UtcNow + GrantLifetime;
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
                builder.AddBinding(Gated());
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
        var directory = Directory.CreateTempSubdirectory("dotboxd-audit-");
        try
        {
            await AssertFileGrantExpiryKeepsAuditAsync(directory.FullName);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static async Task AssertFileGrantExpiryKeepsAuditAsync(string root)
    {
        var expiresAt = DateTimeOffset.UtcNow + GrantLifetime;
        var policy = SandboxPolicyBuilder.Create()
            .GrantFileWrite(root, 100, allowCreate: true)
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
        Assert.Equal("ok", await File.ReadAllTextAsync(Path.Combine(root, "a.txt")));
        Assert.Single(outcome.Result.AuditEvents, e => e.BindingId == "file.writeText" && e.Success);
    }

    [Fact]
    public async Task Grant_checked_by_a_resource_validator_can_expire_after_the_call()
    {
        var expiresAt = DateTimeOffset.UtcNow + GrantLifetime;
        var policy = SandboxPolicyBuilder.Create()
            .Grant(GatedCapability, new { }, SandboxEffect.HostStateRead)
            .WithFuel(1_000)
            .Build();

        var outcome = await ExecuteAsync(
            Module(Call(GatedBindingId), Call(WaitBindingId)),
            Expiring(policy, GatedCapability, expiresAt),
            configure: builder =>
            {
                builder.AddBinding(Gated() with { AuditResourceValidator = static (_, _) => true });
                builder.AddBinding(WaitUntilExpired(expiresAt));
            });

        Assert.True(outcome.Result.Succeeded, outcome.Result.Error?.SafeMessage);
        Assert.Single(outcome.Result.AuditEvents, e => e.BindingId == GatedBindingId && e.Success);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Evidence_that_only_fits_a_grant_expired_before_the_run_is_rejected(bool throughWorker)
    {
        var policy = SandboxPolicyBuilder.Create()
            .GrantHostMessageWrite(allowedTargets: ["allowed"])
            .WithFuel(1_000)
            .Build();
        var expired = new CapabilityGrant(
            PluginMessageBindings.CapabilityId,
            new Dictionary<string, string> { ["allowedTargets"] = "other" },
            DateTimeOffset.UtcNow.AddMinutes(-1));
        var forging = new TransformingInterpreter((_, result) => ReplaceFirstAudit(
            result,
            e => e.Kind == BindingAuditKinds.PluginMessage,
            e => e with { ResourceId = "target:other" }));

        var outcome = await ExecuteAsync(
            Module(Call(PluginMessageBindings.SendBindingId, "allowed", "hello")),
            policy with { Grants = [expired, .. policy.Grants] },
            forging,
            builder =>
            {
                builder.AddPluginMessageBindings(new InMemoryPluginMessageSink());
                builder.UseWorkerClient(new InterpreterWorker(forging), SandboxWorkerProfile.HardenedOutOfProcess);
            },
            Options(throughWorker));

        Assert.False(outcome.Result.Succeeded);
        Assert.Equal(SandboxErrorCode.HostFailure, outcome.Result.Error!.Code);
        Assert.DoesNotContain(outcome.Observed, e => e.Kind == BindingAuditKinds.PluginMessage);
    }

    private static BindingDescriptor Gated()
        => AuditedBinding(GatedBindingId) with
        {
            Effects = SandboxEffect.Cpu | SandboxEffect.HostStateRead,
            RequiredCapability = GatedCapability,
            Safety = BindingSafety.ReadOnlyExternal,
            GrantValidator = static (_, _) => { },
            Invoke = static (context, _, _) =>
            {
                var timestamp = context.AuditTimestamp();
                context.Audit.Write(new SandboxAuditEvent(
                    context.RunId,
                    BindingAuditKinds.BindingCall,
                    timestamp,
                    true,
                    BindingId: GatedBindingId,
                    CapabilityId: GatedCapability,
                    Effect: SandboxEffect.HostStateRead,
                    ResourceId: "test:gated",
                    Fields: context.BindingAuditFields("test", timestamp)));
                return ValueTask.FromResult(SandboxValue.Unit);
            }
        };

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
}
