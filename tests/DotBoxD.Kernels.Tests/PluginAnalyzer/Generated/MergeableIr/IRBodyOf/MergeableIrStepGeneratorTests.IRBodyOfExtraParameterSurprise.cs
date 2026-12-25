namespace DotBoxD.Kernels.Tests.PluginAnalyzer.Generated;

public sealed partial class MergeableIrStepGeneratorTests
{
    [Fact]
    public void Generator_rejects_ir_body_method_with_an_extra_ordinary_parameter()
    {
        var result = RunGenerator("""
            using System;
            using System.Collections.Generic;
            using DotBoxD.Abstractions;
            using DotBoxD.Kernels;

            namespace Sample;

            public sealed record ProbeEvent([property: Capability("probe.read.distance")] int Distance);

            public sealed class StepPipeline<T>
            {
                private readonly List<LoweredPipelineStep> _steps = new();

                public StepPipeline<T> Where(
                    Func<T, bool> predicate,
                    int limit = 1,
                    [IRBodyOf(nameof(predicate))] IRFunc<T, bool>? irPredicate = null)
                {
                    _steps.Add((irPredicate ?? throw new InvalidOperationException("not lowered")).Step);
                    return this;
                }
            }

            public static class Usage
            {
                public static StepPipeline<ProbeEvent> Configure(StepPipeline<ProbeEvent> pipeline)
                    => pipeline.Where(e => e.Distance > 0);
            }
            """);

        Assert.Single(result.Diagnostics, diagnostic => diagnostic.Id == "DBXK100");
        Assert.DoesNotContain(
            result.GeneratedTrees,
            tree => tree.FilePath.Contains("LoweredPipelineStep_", StringComparison.Ordinal));
        Assert.DoesNotContain(
            result.GeneratedTrees,
            tree => tree.FilePath.Contains("DotBoxDMergeableIrStepInterceptors", StringComparison.Ordinal));
    }
}
