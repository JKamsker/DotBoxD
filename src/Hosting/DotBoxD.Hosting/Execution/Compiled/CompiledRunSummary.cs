using System.Globalization;
using System.Runtime.CompilerServices;
using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Compiler;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Sandbox;

namespace DotBoxD.Hosting.Execution.Compiled;

/// <summary>
/// Builds a compiled run's RunSummary audit event. Everything but the usage counters is the same for every run of
/// one artifact under one plan, so the field template and the message text around the fuel counter are built once
/// per artifact and reused; the event's content is unchanged.
/// </summary>
internal static class CompiledRunSummary
{
    private static readonly ConditionalWeakTable<CompiledArtifact, Shape> Shapes = new();

    public static SandboxAuditEvent Create(
        SandboxRunId runId,
        DateTimeOffset startedAt,
        ExecutionPlan plan,
        CompiledExecutable executable,
        ResourceMeter budget,
        bool success,
        SandboxError? error)
    {
        var shape = GetShape(plan, executable, budget.Limits);
        return new SandboxAuditEvent(
            runId,
            "RunSummary",
            startedAt,
            success,
            ResourceId: shape.ResourceId,
            ErrorCode: error?.Code,
            Message: string.Concat(shape.MessagePrefix, budget.FuelUsed.ToString(CultureInfo.InvariantCulture), shape.MessageSuffix),
            Fields: shape.Template.Fields(budget));
    }

    private static Shape GetShape(ExecutionPlan plan, CompiledExecutable executable, ResourceLimits limits)
    {
        var artifact = executable.Artifact;
        if (Shapes.TryGetValue(artifact, out var shape) &&
            ReferenceEquals(shape.Template.Plan, plan) &&
            ReferenceEquals(shape.Template.Limits, limits) &&
            string.Equals(shape.MaterializationStatus, executable.MaterializationStatus, StringComparison.Ordinal))
        {
            return shape;
        }

        shape = new Shape(plan, executable, limits);
        Shapes.AddOrUpdate(artifact, shape);
        return shape;
    }

    private sealed class Shape
    {
        public Shape(ExecutionPlan plan, CompiledExecutable executable, ResourceLimits limits)
        {
            var artifact = executable.Artifact;
            var cacheStatus = artifact.CacheStatus.ToString();
            MaterializationStatus = executable.MaterializationStatus;
            Template = new RunSummaryAuditTemplate(
                plan,
                limits,
                ExecutionMode.Compiled,
                cacheStatus,
                artifact.RuntimeForm.ToString(),
                artifact.Manifest.CacheKey,
                artifact.ArtifactHash,
                MaterializationStatus);
            ResourceId = $"module:{plan.ModuleHash}";
            MessagePrefix = $"mode=compiled runtimeForm={artifact.RuntimeForm} cacheStatus={cacheStatus} " +
                            $"materializationStatus={MaterializationStatus} " +
                            $"cacheKey={artifact.Manifest.CacheKey} artifact={artifact.ArtifactHash} " +
                            $"plan={plan.PlanHash} policy={plan.PolicyHash} policyId={Template.PolicyId} " +
                            $"bindings={plan.BindingManifestHash} fuel=";
            MessageSuffix = $"/{limits.MaxFuel}";
        }

        public RunSummaryAuditTemplate Template { get; }

        public string MaterializationStatus { get; }

        public string ResourceId { get; }

        public string MessagePrefix { get; }

        public string MessageSuffix { get; }
    }
}
