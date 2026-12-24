using System.Diagnostics;
using DotBoxD.Hosting.Execution;
using DotBoxD.Kernels.Policies;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Kernels.Serialization.Json.Hosting;

namespace DotBoxD.Kernels.Benchmarks.Interpreter;

[DotBoxD.Services.Attributes.RpcService(Name = "ProbeWorld")]
public interface IHostBindingProbeWorld
{
    [HostBinding(HostBindingCallProbe.DotBinding, HostBindingCallProbe.Capability,
        SandboxEffect.Cpu | SandboxEffect.Alloc | SandboxEffect.HostStateRead)]
    ValueTask<HostBindingProbeDot> GetDotAsync(string id);

    [HostBinding(HostBindingCallProbe.PowerBinding, HostBindingCallProbe.Capability,
        SandboxEffect.Cpu | SandboxEffect.HostStateRead)]
    ValueTask<int> GetPowerAsync(string id);
}

public sealed record HostBindingProbeDot(
    string Id, int X, int Y, bool Alive, bool CoolingDown, bool RecentlyFought, bool JustSpawned);

/// <summary>
/// Stopwatch probe for one sandboxed host-binding call from a kernel, the cost DotArena's pushdown mode pays
/// per bot and per neighbour (issue #1633). A kernel loop calls an <c>AddBindingsFrom</c> host service: once
/// returning a 7-field DTO, once returning an <c>int</c>, and once not at all, in both execution modes.
/// Subtracting the rows splits a call into the kernel loop, the fixed per-call framework cost (capability and
/// budget checks, audit, async plumbing) and the per-record cost (DTO marshalling and return metering).
/// Run with <c>dotnet run -c Release -- --probe-host-binding-calls</c>.
/// </summary>
internal static class HostBindingCallProbe
{
    public const string Capability = "probe.world.read";
    public const string DotBinding = "probe.world.dot";
    public const string PowerBinding = "probe.world.power";
    private const int Iterations = 2_000;
    private const int Runs = 400;

    public static async Task RunAsync()
    {
        using var host = SandboxHost.Create(builder =>
        {
            builder.AddDefaultPureBindings();
            builder.AddBindingsFrom<IHostBindingProbeWorld>(new World());
            builder.UseInterpreter();
            builder.UseCompilerIfAvailable();
        });
        var policy = SandboxPolicyBuilder.Create()
            .Grant(Capability, new { }, SandboxEffect.Cpu | SandboxEffect.Alloc | SandboxEffect.HostStateRead)
            .AllowRuntimeAsync()
            .AllowPureComputation()
            .WithFuel(long.MaxValue)
            .WithMaxLoopIterations(long.MaxValue)
            .WithMaxAllocatedBytes(long.MaxValue)
            .WithMaxHostCalls(int.MaxValue)
            .WithWallTime(TimeSpan.FromMinutes(5))
            .Build();

        Console.WriteLine($"{Iterations:N0} calls per run, {Runs} timed runs per row; ns and bytes per loop iteration");
        foreach (var mode in new[] { ExecutionMode.Compiled, ExecutionMode.Interpreted })
        {
            var loop = await MeasureAsync(host, policy, mode, LoopBody(binding: null));
            var scalar = await MeasureAsync(host, policy, mode, LoopBody(PowerBinding));
            var record = await MeasureAsync(host, policy, mode, LoopBody(DotBinding));
            Console.WriteLine($"{mode}:");
            Console.WriteLine($"  kernel loop only        {loop.Nanoseconds,8:N0} ns {loop.Bytes,7:N0} B");
            Console.WriteLine($"  + int-returning call    {scalar.Nanoseconds,8:N0} ns {scalar.Bytes,7:N0} B" +
                $"  (per call: {scalar.Nanoseconds - loop.Nanoseconds:N0} ns)");
            Console.WriteLine($"  + DTO-returning call    {record.Nanoseconds,8:N0} ns {record.Bytes,7:N0} B" +
                $"  (DTO over int: {record.Nanoseconds - scalar.Nanoseconds:N0} ns)");
        }
    }

    private static async Task<(double Nanoseconds, double Bytes)> MeasureAsync(
        SandboxHost host,
        SandboxPolicy policy,
        ExecutionMode mode,
        string body)
    {
        var module = await host.ImportJsonAsync(ModuleJson(body));
        var plan = await host.PrepareAsync(module, policy);
        var options = new SandboxExecutionOptions { Mode = mode, AllowFallbackToInterpreter = false };
        var input = SandboxValue.FromInt32(Iterations);
        for (var i = 0; i < Runs / 4; i++)
        {
            await ExecuteAsync(host, plan, input, options);
        }

        var allocated = GC.GetTotalAllocatedBytes(precise: true);
        var stopwatch = Stopwatch.StartNew();
        for (var i = 0; i < Runs; i++)
        {
            await ExecuteAsync(host, plan, input, options);
        }

        var calls = (double)Runs * Iterations;
        return (
            stopwatch.Elapsed.TotalNanoseconds / calls,
            (GC.GetTotalAllocatedBytes(precise: true) - allocated) / calls);
    }

    private static async Task ExecuteAsync(
        SandboxHost host,
        ExecutionPlan plan,
        SandboxValue input,
        SandboxExecutionOptions options)
    {
        var result = await host.ExecuteAsync(plan, "main", input, options);
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(result.Error?.SafeMessage ?? "execution failed");
        }
    }

    // sum += field X of the DTO, the int itself, or the loop index when there is no call.
    private static string LoopBody(string? binding)
        => binding switch
        {
            null => """{ "var": "i" }""",
            PowerBinding => $$"""{ "call": "{{PowerBinding}}", "args": [{ "string": "dot-1" }] }""",
            _ => $$"""
                {
                  "call": "record.get",
                  "args": [{ "call": "{{binding}}", "args": [{ "string": "dot-1" }] }, { "i32": 1 }]
                }
                """
        };

    private static string ModuleJson(string value)
        => $$"""
        {
          "id": "host-binding-call-probe",
          "version": "1.0.0",
          "capabilityRequests": [{ "id": "{{Capability}}" }],
          "functions": [
            {
              "id": "main",
              "visibility": "entrypoint",
              "parameters": [{ "name": "iterations", "type": "I32" }],
              "returnType": "I32",
              "body": [
                { "op": "set", "name": "sum", "value": { "i32": 0 } },
                {
                  "op": "forRange",
                  "local": "i",
                  "start": { "i32": 0 },
                  "end": { "var": "iterations" },
                  "body": [
                    { "op": "set", "name": "sum", "value": { "op": "add", "left": { "var": "sum" }, "right": {{value}} } }
                  ]
                },
                { "op": "return", "value": { "var": "sum" } }
              ]
            }
          ]
        }
        """;

    private sealed class World : IHostBindingProbeWorld
    {
        private readonly HostBindingProbeDot _dot = new("dot-1", 1, 2, true, false, false, true);

        public ValueTask<HostBindingProbeDot> GetDotAsync(string id) => ValueTask.FromResult(_dot);

        public ValueTask<int> GetPowerAsync(string id) => ValueTask.FromResult(1);
    }
}
