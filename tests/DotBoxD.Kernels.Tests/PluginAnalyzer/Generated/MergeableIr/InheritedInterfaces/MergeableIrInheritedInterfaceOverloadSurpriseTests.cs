namespace DotBoxD.Kernels.Tests.PluginAnalyzer.Generated;

public sealed partial class MergeableIrStepGeneratorTests
{
    [Fact]
    public void Generator_lowers_marked_call_when_step_overloads_are_inherited_from_a_base_interface()
    {
        var result = RunGeneratorAndAssertCompiles("""
            using System;
            using DotBoxD.Abstractions;

            namespace Sample;

            public sealed record ProbeEvent(int Distance);

            public interface IBasePipeline<T>
            {
                IBasePipeline<T> Where(
                    [LowerToIr(LoweredPipelineStepKind.Filter)] Func<T, bool> predicate);

                IBasePipeline<T> Where(LoweredPipelineStep step);
            }

            public interface IDerivedPipeline<T> : IBasePipeline<T>;

            public static class Usage
            {
                public static IBasePipeline<ProbeEvent> Configure(IDerivedPipeline<ProbeEvent> pipeline)
                    => pipeline.Where(item => item.Distance > 0);
            }
            """);

        Assert.DoesNotContain(result.Diagnostics, diagnostic => diagnostic.Id == "DBXK100");
        Assert.Contains("LoweredPipelineStepKind.Filter", GeneratedSource(result), StringComparison.Ordinal);
        Assert.Contains("DotBoxDMergeableIrStepInterceptors", GeneratedHintNames(result), StringComparison.Ordinal);
    }
}
