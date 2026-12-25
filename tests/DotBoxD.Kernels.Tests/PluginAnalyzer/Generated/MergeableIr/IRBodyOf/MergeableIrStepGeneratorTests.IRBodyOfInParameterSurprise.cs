namespace DotBoxD.Kernels.Tests.PluginAnalyzer.Generated;

public sealed partial class MergeableIrStepGeneratorTests
{
    [Fact]
    public void Generator_allows_factory_result_for_in_ir_body_parameter()
    {
        var result = RunGeneratorAndAssertCompiles("""
            using System;
            using DotBoxD.Abstractions;
            using DotBoxD.Kernels;

            namespace Sample;

            public sealed record ProbeEvent(int Distance);

            public sealed class StepPipeline<T>
            {
                public StepPipeline<T> Where(
                    Func<T, bool> predicate,
                    [IRBodyOf(nameof(predicate))] in IRFunc<T, bool>? irPredicate = null)
                    => this;
            }

            public static class Usage
            {
                public static StepPipeline<ProbeEvent> Configure(StepPipeline<ProbeEvent> pipeline)
                    => pipeline.Where(e => e.Distance > 0);
            }
            """);

        var generated = GeneratedSource(result);

        Assert.Contains(
            "in global::DotBoxD.Abstractions.IRFunc<global::Sample.ProbeEvent, bool>? @irPredicate",
            generated,
            StringComparison.Ordinal);
        Assert.Contains("@irPredicate: global::", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("@irPredicate: in global::", generated, StringComparison.Ordinal);
    }
}
