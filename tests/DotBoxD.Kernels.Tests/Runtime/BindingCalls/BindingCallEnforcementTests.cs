using DotBoxD.Capabilities;
using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Policies;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Kernels.Serialization.Json.Hosting;
using Request = DotBoxD.Capabilities.CapabilityRequest;
using SandboxHost = DotBoxD.Hosting.Execution.SandboxHost;

namespace DotBoxD.Kernels.Tests.Runtime.BindingCalls;

/// <summary>
/// Whole runs through framework host-service bindings, compiled and interpreted: everything that can change between
/// two calls of one run still stops the second call, with the same error, host side effects and audit trail.
/// </summary>
public sealed class BindingCallEnforcementTests
{
    private const string Capability = "test.world.read";
    private const string FirstId = "test.world.first";
    private const string SecondId = "test.world.second";

    [Theory]
    [InlineData(ExecutionMode.Compiled)]
    [InlineData(ExecutionMode.Interpreted)]
    public async Task Successful_calls_are_each_audited(ExecutionMode mode)
    {
        var world = new World();
        using var host = Host(world);
        var before = DateTimeOffset.UtcNow;

        var result = await RunAsync(host, Granted().Build(), mode);

        var after = DateTimeOffset.UtcNow;
        Assert.True(result.Succeeded, result.Error?.SafeMessage);
        Assert.Equal(["first:a", "second:b,1", "first:c"], world.Calls);
        var calls = BindingAudits(result);
        Assert.Equal([FirstId, SecondId, FirstId], calls.Select(e => e.BindingId));
        Assert.Equal(["entity:a", "entity:b", "entity:c"], calls.Select(e => e.ResourceId));
        Assert.All(calls, e =>
        {
            Assert.True(e.Success);
            Assert.Equal(Capability, e.CapabilityId);
            Assert.InRange(e.Timestamp, before, after);
            Assert.Equal(TimeSpan.Zero, e.Timestamp.Offset);
            var duration = double.Parse(e.Fields!["durationMs"], System.Globalization.CultureInfo.InvariantCulture);
            Assert.InRange(duration, 0, (after - before).TotalMilliseconds + 0.001);
        });
        Assert.Equal(calls.Select(e => e.Timestamp).Order(), calls.Select(e => e.Timestamp));
    }

    [Theory]
    [InlineData(ExecutionMode.Compiled)]
    [InlineData(ExecutionMode.Interpreted)]
    public async Task Total_host_call_limit_stops_the_run_before_the_next_host_call(ExecutionMode mode)
    {
        var world = new World();
        using var host = Host(world);

        var result = await RunAsync(host, Granted().WithMaxHostCalls(2).Build(), mode);

        AssertStopped(result, world, SandboxErrorCode.QuotaExceeded, "first:a", "second:b,1");
        Assert.Equal($"host call budget exhausted at {FirstId}", result.Error!.SafeMessage);
    }

    [Theory]
    [InlineData(ExecutionMode.Compiled)]
    [InlineData(ExecutionMode.Interpreted)]
    public async Task Run_cancelled_by_a_host_call_makes_no_further_host_call(ExecutionMode mode)
    {
        using var cancellation = new CancellationTokenSource();
        var world = new World { OnFirstCall = cancellation.Cancel };
        using var host = Host(world);

        var result = await RunAsync(host, Granted().Build(), mode, cancellationToken: cancellation.Token);

        // The call that was running when the run was cancelled reports the cancellation, not a success.
        AssertStopped(result, world, SandboxErrorCode.Cancelled, "first:a");
        Assert.Equal(SandboxErrorCode.Cancelled, Assert.Single(BindingAudits(result)).ErrorCode);
    }

    [Theory]
    [InlineData(ExecutionMode.Compiled)]
    [InlineData(ExecutionMode.Interpreted)]
    public async Task Host_call_that_outlasts_the_deadline_times_out_and_is_the_last(ExecutionMode mode)
    {
        var world = new World { OnFirstCall = () => Thread.Sleep(400) };
        using var host = Host(world);

        var result = await RunAsync(host, Granted().WithWallTime(TimeSpan.FromMilliseconds(250)).Build(), mode);

        AssertStopped(result, world, SandboxErrorCode.Timeout, "first:a");
        Assert.Equal(SandboxErrorCode.Timeout, Assert.Single(BindingAudits(result)).ErrorCode);
    }

    [Theory]
    [InlineData(ExecutionMode.Compiled)]
    [InlineData(ExecutionMode.Interpreted)]
    public async Task Failing_host_call_is_reported_without_its_message(ExecutionMode mode)
    {
        var world = new World { OnFirstCall = () => throw new InvalidOperationException("secret detail") };
        using var host = Host(world);

        var result = await RunAsync(host, Granted().Build(), mode);

        AssertStopped(result, world, SandboxErrorCode.BindingFailure, "first:a");
        Assert.Equal($"binding '{FirstId}' failed", result.Error!.SafeMessage);
    }

    [Theory]
    [InlineData(ExecutionMode.Compiled, SandboxErrorCode.PermissionDenied)]
    // The interpreter's post-run audit validation also rejects the first call's evidence once the grant has expired.
    [InlineData(ExecutionMode.Interpreted, SandboxErrorCode.HostFailure)]
    public async Task Grant_that_expires_during_a_host_call_denies_the_next_call(ExecutionMode mode, SandboxErrorCode expected)
    {
        var world = new World { OnFirstCall = () => Thread.Sleep(700) };
        using var host = Host(world);
        var granted = Granted().Build();
        var expiresAt = DateTimeOffset.UtcNow.AddMilliseconds(600);

        var result = await RunAsync(
            host, granted with { Grants = [.. granted.Grants.Select(g => g with { ExpiresAt = expiresAt })] }, mode);

        AssertStopped(result, world, expected, "first:a");
    }

    [Theory]
    [InlineData(ExecutionMode.Compiled, SandboxErrorCode.PermissionDenied)]
    [InlineData(ExecutionMode.Interpreted, SandboxErrorCode.HostFailure)] // As above: the evidence is revoked too.
    public async Task Shared_policy_replaced_by_a_host_call_denies_the_next_call(ExecutionMode mode, SandboxErrorCode expected)
    {
        var identity = new PluginIdentity("binding.calls", "1");
        using var store = new CapabilityPolicyStore();
        Request[] requests = [new(Capability), new(RuntimeCapabilityIds.Async)];
        var shared = store.Publish(identity, requests, [new(Capability), new(RuntimeCapabilityIds.Async)]);
        var world = new World { OnFirstCall = () => store.Publish(identity, requests, []) };
        using var host = Host(world);

        // The session does not carry the store's revocation token, so the replacement does not cancel the run and
        // only the per-call admission can stop it.
        var session = new CapabilitySession(identity, shared.Version) { PolicyToken = shared.RevocationToken };
        var result = await RunAsync(host, Granted().WithCapabilityPolicy(shared).Build(), mode, session);

        AssertStopped(result, world, expected, "first:a");
    }

    [Theory]
    [InlineData(ExecutionMode.Compiled)]
    [InlineData(ExecutionMode.Interpreted)]
    public async Task Alternating_policies_on_one_host_never_share_a_decision(ExecutionMode mode)
    {
        var world = new World();
        using var host = Host(world);
        for (var i = 0; i < 3; i++)
        {
            world.Calls.Clear();
            Assert.True((await RunAsync(host, Granted().Build(), mode)).Succeeded);
            Assert.Equal(3, world.Calls.Count);

            world.Calls.Clear();
            AssertStopped(
                await RunAsync(host, Granted().WithMaxHostCalls(1).Build(), mode),
                world,
                SandboxErrorCode.QuotaExceeded,
                "first:a");
        }
    }

    private static void AssertStopped(
        SandboxExecutionResult result,
        World world,
        SandboxErrorCode expected,
        params string[] calls)
    {
        Assert.False(result.Succeeded);
        Assert.Equal(calls, world.Calls);
        Assert.Equal(expected, result.Error!.Code);
    }

    private static SandboxAuditEvent[] BindingAudits(SandboxExecutionResult result)
        => [.. result.AuditEvents.Where(e => e.Kind == BindingAuditKinds.BindingCall)];

    private static SandboxPolicyBuilder Granted()
        => SandboxPolicyBuilder.Create()
            .Grant(Capability, new { }, SandboxEffect.HostStateRead)
            .AllowRuntimeAsync()
            .WithFuel(10_000)
            .WithWallTime(TimeSpan.FromSeconds(30));

    private static SandboxHost Host(World world)
        => SandboxHost.Create(builder =>
        {
            builder.AddBindingsFrom<IWorld>(world);
            builder.UseInterpreter();
            builder.UseCompilerIfAvailable();
        });

    private static async Task<SandboxExecutionResult> RunAsync(
        SandboxHost host,
        SandboxPolicy policy,
        ExecutionMode mode,
        CapabilitySession? session = null,
        CancellationToken cancellationToken = default)
        => await ExecuteAsync(host, await PrepareAsync(host, policy), mode, session, cancellationToken);

    private static async Task<ExecutionPlan> PrepareAsync(SandboxHost host, SandboxPolicy policy)
        => await host.PrepareAsync(await host.ImportJsonAsync(ModuleJson), policy);

    private static async Task<SandboxExecutionResult> ExecuteAsync(
        SandboxHost host,
        ExecutionPlan plan,
        ExecutionMode mode,
        CapabilitySession? session = null,
        CancellationToken cancellationToken = default)
    {
        var result = await host.ExecuteAsync(
            plan,
            "main",
            SandboxValue.Unit,
            new SandboxExecutionOptions { Mode = mode, AllowFallbackToInterpreter = false, CapabilitySession = session },
            cancellationToken);
        Assert.Equal(mode, result.ActualMode);
        return result;
    }

    public interface IWorld
    {
        [HostBinding(FirstId, Capability, SandboxEffect.Cpu | SandboxEffect.HostStateRead)]
        int First(string id);

        [HostBinding(SecondId, Capability, SandboxEffect.Cpu | SandboxEffect.HostStateRead)]
        ValueTask<int> SecondAsync(string id, int radius);
    }

    private sealed class World : IWorld
    {
        public List<string> Calls { get; } = [];
        public Action? OnFirstCall { get; init; }

        public int First(string id) => Record($"first:{id}");

        public ValueTask<int> SecondAsync(string id, int radius) => ValueTask.FromResult(Record($"second:{id},{radius}"));

        private int Record(string call)
        {
            Calls.Add(call);
            if (Calls.Count == 1)
            {
                OnFirstCall?.Invoke();
            }

            return Calls.Count;
        }
    }

    private const string ModuleJson = $$"""
        {
          "id": "binding-calls", "version": "1.0.0", "targetSandboxVersion": "1.0.0",
          "capabilityRequests": [{ "id": "{{Capability}}" }, { "id": "{{RuntimeCapabilityIds.Async}}" }],
          "functions": [{
            "id": "main", "visibility": "entrypoint", "parameters": [], "returnType": "I32",
            "body": [{
              "op": "return",
              "value": {
                "op": "add",
                "left": {
                  "op": "add",
                  "left": { "call": "{{FirstId}}", "args": [{ "string": "a" }] },
                  "right": { "call": "{{SecondId}}", "args": [{ "string": "b" }, { "i32": 1 }] }
                },
                "right": { "call": "{{FirstId}}", "args": [{ "string": "c" }] }
              }
            }]
          }]
        }
        """;
}
