using System.Globalization;
using System.Reflection;
using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Policies;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Kernels.Serialization.Json.Hosting;

namespace DotBoxD.Kernels.Tests.PluginAnalyzer.HostBinding;

/// <summary>
/// Framework host-service bindings write their audit through the invocation sink the runtime hands them instead of
/// an AsyncLocal-flowed one. The recorded trail must not change: these tests run the same kernel against bindings
/// that take the explicit path and against the same bindings forced onto the ambient path, in both execution modes
/// and concurrently, and compare every event field except the clock-derived timestamp and duration.
/// </summary>
public sealed class HostServiceAuditTrailTests
{
    private const string Capability = "probe.audit.read";
    private const string OneId = "probe.audit.one";
    private const string TwoId = "probe.audit.two";
    private const string SlowId = "probe.audit.slow";
    private const string FailId = "probe.audit.fail";

    public static TheoryData<ExecutionMode> Modes() => new() { ExecutionMode.Compiled, ExecutionMode.Interpreted };

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task Explicit_and_ambient_audit_paths_record_the_same_trail(ExecutionMode mode)
    {
        var explicitTrail = Trail(await RunAsync(ExplicitHost(), SuccessKernel, mode));
        var ambientTrail = Trail(await RunAsync(AmbientHost(), SuccessKernel, mode));

        Assert.Equal(ambientTrail, explicitTrail);
        Assert.Equal(
            [$"entity:a {OneId}", $"entity:b {TwoId}", $"entity:c {SlowId}", $"entity:d {OneId}"],
            BindingCalls(explicitTrail).Select(e => $"{e.ResourceId} {e.BindingId}"));
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task Explicit_and_ambient_audit_paths_record_the_same_failure_trail(ExecutionMode mode)
    {
        var explicitResult = await RunAsync(ExplicitHost(), FailingKernel, mode, expectSuccess: false);
        var ambientResult = await RunAsync(AmbientHost(), FailingKernel, mode, expectSuccess: false);

        Assert.Equal(SandboxErrorCode.BindingFailure, explicitResult.Error!.Code);
        Assert.Equal(Trail(ambientResult), Trail(explicitResult));
        var failure = Assert.Single(explicitResult.AuditEvents, e => e.BindingId == FailId);
        Assert.False(failure.Success);
        Assert.Equal(SandboxErrorCode.BindingFailure, failure.ErrorCode);
    }

    [Fact]
    public async Task Compiled_and_interpreted_runs_record_the_same_binding_audits()
    {
        var host = ExplicitHost();
        var compiled = Trail(await RunAsync(host, SuccessKernel, ExecutionMode.Compiled));
        var interpreted = Trail(await RunAsync(host, SuccessKernel, ExecutionMode.Interpreted));

        Assert.Equal(BindingCalls(interpreted), BindingCalls(compiled));
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task Concurrent_runs_each_record_their_own_complete_trail(ExecutionMode mode)
    {
        var host = ExplicitHost();
        var expected = Trail(await RunAsync(host, SuccessKernel, mode));

        var results = await Task.WhenAll(Enumerable.Range(0, 24)
            .Select(_ => Task.Run(() => RunAsync(host, SuccessKernel, mode))));

        Assert.All(results, result => Assert.Equal(expected, Trail(result)));
        Assert.Equal(results.Length, results.Select(r => r.AuditEvents[0].RunId).Distinct().Count());
    }

    private const string SuccessKernel = $$"""
        {
          "op": "add",
          "left": {
            "op": "add",
            "left": { "call": "{{OneId}}", "args": [{ "string": "a" }] },
            "right": { "call": "{{TwoId}}", "args": [{ "string": "b" }, { "i32": 2 }] }
          },
          "right": {
            "op": "add",
            "left": { "call": "{{SlowId}}", "args": [{ "string": "c" }] },
            "right": { "call": "{{OneId}}", "args": [{ "string": "d" }] }
          }
        }
        """;

    private const string FailingKernel = $$"""
        {
          "op": "add",
          "left": { "call": "{{OneId}}", "args": [{ "string": "a" }] },
          "right": { "call": "{{FailId}}", "args": [{ "string": "x" }] }
        }
        """;

    // Every field except the timestamp and the measured duration, which only has to be a non-negative number. The
    // run summary is left out: it reports per-host compilation cache state, which differs between the hosts.
    private static AuditRow[] Trail(SandboxExecutionResult result)
    {
        Assert.NotEmpty(result.AuditEvents);
        var runId = result.AuditEvents[0].RunId;
        Assert.Equal("RunSummary", result.AuditEvents[^1].Kind);
        return result.AuditEvents.Where(e => e.Kind != "RunSummary").Select(e =>
        {
            Assert.Equal(runId, e.RunId);
            return new AuditRow(
                e.SequenceNumber, e.Kind, e.Success, e.BindingId, e.CapabilityId, e.Effect, e.ResourceId,
                e.ErrorCode, e.Message, e.Bytes, Fields(e.Fields));
        }).ToArray();
    }

    private static AuditRow[] BindingCalls(AuditRow[] trail)
        => trail.Where(e => e.Kind == BindingAuditKinds.BindingCall)
            .Select((e, index) => e with { Sequence = index })
            .ToArray();

    private static string Fields(IReadOnlyDictionary<string, string>? fields)
        => fields is null
            ? "<none>"
            : string.Join(";", fields.Select(field => field.Key == "durationMs" ? Duration(field.Value) : $"{field.Key}={field.Value}"));

    private static string Duration(string value)
    {
        Assert.True(double.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture) >= 0);
        return "durationMs=*";
    }

    private static async Task<SandboxExecutionResult> RunAsync(
        SandboxHost host,
        string kernel,
        ExecutionMode mode,
        bool expectSuccess = true)
    {
        var module = await host.ImportJsonAsync(ModuleJson(kernel));
        var plan = await host.PrepareAsync(module, Policy());
        var result = await host.ExecuteAsync(
            plan,
            "main",
            SandboxValue.Unit,
            new SandboxExecutionOptions { Mode = mode, AllowFallbackToInterpreter = false });
        Assert.Equal(expectSuccess, result.Succeeded);
        Assert.Equal(mode, result.ActualMode);
        return result;
    }

    private static SandboxHost ExplicitHost()
        => SandboxHost.Create(builder =>
        {
            builder.AddBindingsFrom<IAuditTrailWorld>(new AuditTrailWorld());
            builder.UseInterpreter();
            builder.UseCompilerIfAvailable();
        });

    // The same framework descriptors behind a wrapping delegate: the runtime no longer sees the framework invoker,
    // so it flows the invocation through the AsyncLocal and the invoker resolves the ambient context.Audit.
    private static SandboxHost AmbientHost()
    {
        var world = new AuditTrailWorld();
        return SandboxHost.Create(builder =>
        {
            foreach (var method in typeof(IAuditTrailWorld).GetMethods())
            {
                var descriptor = HostServiceBindingFactory.CreateBinding(
                    method, method, world, capability: null, method.GetCustomAttribute<HostBindingAttribute>());
                var invoke = descriptor.Invoke;
                builder.AddBinding(descriptor with { Invoke = (context, args, token) => invoke(context, args, token) });
            }

            builder.UseInterpreter();
            builder.UseCompilerIfAvailable();
        });
    }

    private static SandboxPolicy Policy()
        => SandboxPolicyBuilder.Create()
            .Grant(Capability, new { }, SandboxEffect.Cpu | SandboxEffect.HostStateRead)
            .AllowRuntimeAsync()
            .AllowPureComputation()
            .WithFuel(100_000)
            .WithMaxHostCalls(100)
            .WithWallTime(TimeSpan.FromSeconds(30))
            .Build();

    private static string ModuleJson(string value)
        => $$"""
        {
          "id": "host-service-audit-trail",
          "version": "1.0.0",
          "capabilityRequests": [{ "id": "{{Capability}}" }],
          "functions": [
            {
              "id": "main",
              "visibility": "entrypoint",
              "parameters": [],
              "returnType": "I32",
              "body": [{ "op": "return", "value": {{value}} }]
            }
          ]
        }
        """;

    private sealed record AuditRow(
        long Sequence,
        string Kind,
        bool Success,
        string? BindingId,
        string? CapabilityId,
        SandboxEffect Effect,
        string? ResourceId,
        SandboxErrorCode? ErrorCode,
        string? Message,
        long? Bytes,
        string Fields);

    public interface IAuditTrailWorld
    {
        [HostBinding(OneId, Capability, SandboxEffect.Cpu | SandboxEffect.HostStateRead)]
        int One(string id);

        [HostBinding(TwoId, Capability, SandboxEffect.Cpu | SandboxEffect.HostStateRead)]
        int Two(string id, int value);

        [HostBinding(SlowId, Capability, SandboxEffect.Cpu | SandboxEffect.HostStateRead)]
        ValueTask<int> SlowAsync(string id);

        [HostBinding(FailId, Capability, SandboxEffect.Cpu | SandboxEffect.HostStateRead)]
        int Fail(string id);
    }

    private sealed class AuditTrailWorld : IAuditTrailWorld
    {
        public int One(string id) => id.Length;

        public int Two(string id, int value) => id.Length + value;

        // Completes on another thread, so the binding takes the pending path and audits from its continuation.
        public async ValueTask<int> SlowAsync(string id)
        {
            await Task.Yield();
            return id.Length;
        }

        public int Fail(string id) => throw new InvalidOperationException("host failure for " + id);
    }
}
