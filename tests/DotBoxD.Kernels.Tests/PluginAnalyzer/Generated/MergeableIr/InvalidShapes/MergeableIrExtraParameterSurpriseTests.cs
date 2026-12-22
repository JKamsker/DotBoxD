using System.Globalization;

namespace DotBoxD.Kernels.Tests.PluginAnalyzer.Generated;

public sealed partial class MergeableIrStepGeneratorTests
{
    [Fact]
    public void LowerToIr_method_with_extra_parameter_reports_DBXK100_without_lowered_output()
    {
        var result = RunGenerator("""
            using System;
            using DotBoxD.Abstractions;
            using DotBoxD.Kernels;

            namespace Sample;

            public sealed record ProbeEvent(int Distance);

            public sealed class StepPipeline<T>
            {
                public StepPipeline<T> Where(
                    [LowerToIr(LoweredPipelineStepKind.Filter)] Func<T, bool> predicate,
                    int limit)
                    => throw new InvalidOperationException("not lowered");

                public StepPipeline<T> Where(LoweredPipelineStep step)
                    => this;
            }

            public static class Usage
            {
                public static StepPipeline<ProbeEvent> Configure(StepPipeline<ProbeEvent> pipeline)
                    => pipeline.Where(e => e.Distance > 0, 1);
            }
            """);

        var diagnostic = Assert.Single(result.Diagnostics, candidate => candidate.Id == "DBXK100");
        var message = diagnostic.GetMessage(CultureInfo.InvariantCulture);
        Assert.Contains("LowerToIr", message, StringComparison.Ordinal);
        Assert.Contains("parameter", message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(
            result.GeneratedTrees,
            tree => tree.FilePath.Contains("LoweredPipelineStep_", StringComparison.Ordinal));
        Assert.DoesNotContain(
            result.GeneratedTrees,
            tree => tree.FilePath.Contains("DotBoxDMergeableIrStepInterceptors", StringComparison.Ordinal));
    }

    [Fact]
    public void LowerToIr_method_with_multiple_extra_parameters_reports_DBXK100_without_lowered_output()
    {
        var result = RunGenerator("""
            using System;
            using DotBoxD.Abstractions;
            using DotBoxD.Kernels;

            namespace Sample;

            public sealed record ProbeEvent(int Distance);

            public sealed class StepPipeline<T>
            {
                public StepPipeline<T> Where(
                    [LowerToIr(LoweredPipelineStepKind.Filter)] Func<T, bool> predicate,
                    int limit,
                    int offset)
                    => throw new InvalidOperationException("not lowered");

                public StepPipeline<T> Where(LoweredPipelineStep step)
                    => this;
            }

            public static class Usage
            {
                public static StepPipeline<ProbeEvent> Configure(StepPipeline<ProbeEvent> pipeline)
                    => pipeline.Where(e => e.Distance > 0, 1, 2);
            }
            """);

        var diagnostic = Assert.Single(result.Diagnostics, candidate => candidate.Id == "DBXK100");
        var message = diagnostic.GetMessage(CultureInfo.InvariantCulture);
        Assert.Contains("LowerToIr", message, StringComparison.Ordinal);
        Assert.Contains("parameter", message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(
            result.GeneratedTrees,
            tree => tree.FilePath.Contains("LoweredPipelineStep_", StringComparison.Ordinal));
        Assert.DoesNotContain(
            result.GeneratedTrees,
            tree => tree.FilePath.Contains("DotBoxDMergeableIrStepInterceptors", StringComparison.Ordinal));
    }
}
