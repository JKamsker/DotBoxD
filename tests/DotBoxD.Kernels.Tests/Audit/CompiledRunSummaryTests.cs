using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Policies;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Kernels.Serialization.Json.Hosting;
using DotBoxD.Kernels.Tests._TestSupport;

namespace DotBoxD.Kernels.Tests.Audit;

// Compiled runs reuse a per-artifact run-summary template; each event must still match the dictionary
// RunSummaryAuditFields.Create builds for that run, key for key and in the same order.
public sealed class CompiledRunSummaryTests
{
    [Fact]
    public async Task Reused_template_reports_each_runs_own_usage_exactly_like_the_dictionary_factory()
    {
        var host = SandboxTestHost.Create(compiler: true);
        var module = await host.ImportJsonAsync(LoopJson);
        var plan = await host.PrepareAsync(module, SandboxPolicyBuilder.Create()
            .WithPolicyId("summary-policy")
            .WithFuel(10_000)
            .Build());

        var small = await RunAsync(host, plan, 2);
        var large = await RunAsync(host, plan, 40);

        Assert.NotEqual(small.ResourceUsage.FuelUsed, large.ResourceUsage.FuelUsed);
        AssertMatchesFactory(plan, small);
        AssertMatchesFactory(plan, large);
    }

    [Fact]
    public async Task Field_map_matches_factory_and_is_adopted_by_audit_events()
    {
        var host = SandboxTestHost.Create();
        var module = await host.ImportJsonAsync(SandboxTestHost.PureScoreJson());
        var plan = await host.PrepareAsync(
            module,
            SandboxPolicyBuilder.Create().WithPolicyId("map-policy").WithFuel(5_000).Build());
        var budget = new ResourceMeter(plan.Budget);
        budget.ChargeFuel(123);
        budget.ChargeLoopIteration(4);
        var template = new RunSummaryAuditTemplate(
            plan, budget.Limits, ExecutionMode.Compiled, "Hit", "LoadedAssembly", "key", "artifact", "Materialized");

        var fields = template.Fields(budget);
        var expected = RunSummaryAuditFields.Create(
            plan, budget, ExecutionMode.Compiled, "Hit", "LoadedAssembly", "key", "artifact", "Materialized");

        Assert.Equal(expected.ToList(), fields.ToList());
        Assert.Equal(expected.Count, fields.Count);
        Assert.True(fields.ContainsKey("fuelUsed"));
        Assert.False(fields.TryGetValue("missing", out _));
        Assert.Equal("127", fields["fuelUsed"]);
        var auditEvent = new SandboxAuditEvent(SandboxRunId.New(), "RunSummary", DateTimeOffset.UnixEpoch, true, Fields: fields);
        Assert.Same(fields, auditEvent.Fields);
        Assert.Same(fields, (auditEvent with { SequenceNumber = 3 }).Fields);
    }

    private static async Task<SandboxExecutionResult> RunAsync(
        DotBoxD.Hosting.Execution.SandboxHost host,
        ExecutionPlan plan,
        int count)
    {
        var result = await host.ExecuteAsync(
            plan,
            "main",
            SandboxValue.FromInt32(count),
            new SandboxExecutionOptions { Mode = ExecutionMode.Compiled, AllowFallbackToInterpreter = false });
        Assert.True(result.Succeeded, result.Error?.SafeMessage);
        return result;
    }

    private static void AssertMatchesFactory(ExecutionPlan plan, SandboxExecutionResult result)
    {
        var summary = Assert.Single(result.AuditEvents, e => e.Kind == "RunSummary");
        var fields = summary.Fields!;
        var expected = RunSummaryAuditFields.Create(
            plan,
            result.ResourceUsage,
            plan.Budget,
            ExecutionMode.Compiled,
            fields["cacheStatus"],
            fields["runtimeForm"],
            fields["cacheKey"],
            fields["artifactHash"],
            fields["materializationStatus"]);
        Assert.Equal(expected.ToList(), fields.ToList());
        Assert.Equal($"module:{plan.ModuleHash}", summary.ResourceId);
        Assert.Equal(
            $"mode=compiled runtimeForm={fields["runtimeForm"]} cacheStatus={fields["cacheStatus"]} " +
            $"materializationStatus={fields["materializationStatus"]} cacheKey={fields["cacheKey"]} " +
            $"artifact={result.ArtifactHash} plan={plan.PlanHash} policy={plan.PolicyHash} policyId=summary-policy " +
            $"bindings={plan.BindingManifestHash} fuel={result.ResourceUsage.FuelUsed}/{plan.Budget.MaxFuel}",
            summary.Message);
    }

    private const string LoopJson = """
        {
          "id": "summary-loop",
          "version": "1.0.0",
          "targetSandboxVersion": "1.0.0",
          "functions": [
            {
              "id": "main",
              "visibility": "entrypoint",
              "parameters": [{ "name": "count", "type": "I32" }],
              "returnType": "I32",
              "body": [
                { "op": "set", "name": "total", "value": { "i32": 0 } },
                {
                  "op": "forRange",
                  "local": "i",
                  "start": { "i32": 0 },
                  "end": { "var": "count" },
                  "body": [
                    {
                      "op": "set",
                      "name": "total",
                      "value": { "op": "add", "left": { "var": "total" }, "right": { "var": "i" } }
                    }
                  ]
                },
                { "op": "return", "value": { "var": "total" } }
              ]
            }
          ]
        }
        """;
}
