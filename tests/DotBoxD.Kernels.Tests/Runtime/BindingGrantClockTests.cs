using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Policies;
using DotBoxD.Kernels.Runtime;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Kernels.Serialization.Json.Hosting;
using SandboxHost = DotBoxD.Hosting.Execution.SandboxHost;

namespace DotBoxD.Kernels.Tests.Runtime;

// Binding calls read the wall clock for grant expiry only when some grant can expire.
public sealed class BindingGrantClockTests
{
    private const string Capability = "test.clock";
    private static readonly DateTimeOffset LogicalNow = new(2026, 6, 18, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Policy_without_expiring_grants_uses_a_fixed_clock()
    {
        var policy = Policy(new CapabilityGrant(Capability, new Dictionary<string, string>()));

        Assert.Equal(DateTimeOffset.MinValue, policy.BindingGrantClock);
        Assert.True(policy.GrantsCapability(Capability, policy.BindingGrantClock));
    }

    [Fact]
    public void Any_expiring_grant_keeps_the_live_grant_clock_including_on_copies()
    {
        var permanent = new CapabilityGrant(Capability, new Dictionary<string, string>());
        var expiring = new CapabilityGrant("test.other", new Dictionary<string, string>(), LogicalNow.AddDays(1));
        var policy = Policy(permanent);
        Assert.Equal(DateTimeOffset.MinValue, policy.BindingGrantClock);

        var withExpiry = policy with { Grants = [permanent, expiring] };
        Assert.Equal(LogicalNow, withExpiry.BindingGrantClock);

        var withoutExpiry = withExpiry with { Grants = [permanent] };
        Assert.Equal(DateTimeOffset.MinValue, withoutExpiry.BindingGrantClock);
    }

    [Theory]
    [InlineData(ExecutionMode.Compiled)]
    [InlineData(ExecutionMode.Interpreted)]
    public async Task Binding_call_is_denied_once_its_grant_expires_mid_run(ExecutionMode mode)
    {
        // The first call outlives the grant; the second call in the same run is denied before it reaches the host.
        var calls = 0;
        var expiresAt = DateTimeOffset.MaxValue;
        using var host = SandboxHost.Create(builder =>
        {
            builder.AddBinding(Binding(() =>
            {
                if (Interlocked.Increment(ref calls) == 1)
                {
                    Thread.Sleep(Max(TimeSpan.Zero, expiresAt - DateTimeOffset.UtcNow) + TimeSpan.FromMilliseconds(50));
                }
            }));
            builder.UseInterpreter();
            builder.UseCompilerIfAvailable();
        });
        var module = await host.ImportJsonAsync(CallModuleJson);
        var built = SandboxPolicyBuilder.Create().Grant(Capability, new { }, SandboxEffect.HostStateRead).WithFuel(1_000)
            .WithWallTime(TimeSpan.FromSeconds(5)).Build();
        expiresAt = DateTimeOffset.UtcNow.AddMilliseconds(300);
        var policy = built with { Grants = [.. built.Grants.Select(grant => grant with { ExpiresAt = expiresAt })] };
        var plan = await host.PrepareAsync(module, policy);

        var result = await host.ExecuteAsync(
            plan,
            "main",
            SandboxValue.Unit,
            new SandboxExecutionOptions { Mode = mode, AllowFallbackToInterpreter = false });

        Assert.Equal(1, calls);
        Assert.False(result.Succeeded);
        Assert.Equal(mode, result.ActualMode);

        // The interpreter's post-run audit validation also rejects the first call's evidence (its grant has expired
        // by then) and reports a host failure; either way the run fails closed.
        Assert.Equal(
            mode == ExecutionMode.Compiled ? SandboxErrorCode.PermissionDenied : SandboxErrorCode.HostFailure,
            result.Error?.Code);
    }

    private static TimeSpan Max(TimeSpan left, TimeSpan right) => left > right ? left : right;

    private static SandboxPolicy Policy(params CapabilityGrant[] grants)
        => new(
            "grant-clock-test",
            SandboxEffect.Audit,
            grants,
            new ResourceLimits(MaxFuel: 1_000),
            Deterministic: true,
            LogicalNow: LogicalNow,
            RandomSeed: 1);

    private static BindingDescriptor Binding(Action onCall)
        => new(
            "test.clock.read",
            SemVersion.One,
            [],
            SandboxType.I32,
            SandboxEffect.Cpu | SandboxEffect.HostStateRead,
            Capability,
            BindingCostModel.Fixed(1),
            AuditLevel.PerResource,
            BindingSafety.ReadOnlyExternal,
            (context, _, _) =>
            {
                onCall();
                var started = DateTimeOffset.UtcNow;
                context.Audit.Write(new SandboxAuditEvent(context.RunId, "BindingCall", started, true,
                    BindingId: "test.clock.read", CapabilityId: Capability, Effect: SandboxEffect.HostStateRead,
                    ResourceId: "clock", Fields: context.BindingAuditFields("test", started)));
                return ValueTask.FromResult(SandboxValue.FromInt32(7));
            },
            CompiledBinding.RuntimeStub(typeof(CompiledRuntime).FullName!, nameof(CompiledRuntime.CallBinding)),
            GrantValidator: static (_, _) => { });

    private const string CallModuleJson = """
        {
          "id": "grant-clock-binding",
          "version": "1.0.0",
          "targetSandboxVersion": "1.0.0",
          "functions": [
            {
              "id": "main",
              "visibility": "entrypoint",
              "parameters": [],
              "returnType": "I32",
              "body": [
                {
                  "op": "return",
                  "value": {
                    "op": "add",
                    "left": { "call": "test.clock.read", "args": [] },
                    "right": { "call": "test.clock.read", "args": [] }
                  }
                }
              ]
            }
          ]
        }
        """;
}
