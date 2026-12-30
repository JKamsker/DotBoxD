namespace DotBoxD.Kernels.Tests.PluginAnalyzer.Generated;

public sealed partial class MergeableIrStepGeneratorTests
{
    [Fact]
    public void Generator_lowers_marked_calls_with_an_implicit_instance_receiver()
    {
        var result = RunGeneratorAndAssertCompiles(
            """
            using System;
            using System.Collections.Generic;
            using DotBoxD.Abstractions;
            using DotBoxD.Kernels;

            namespace Sample;

            public sealed class StepPipeline<T>
            {
                private readonly List<LoweredPipelineStep> _steps = new();

                public StepPipeline<T> Where(
                    [LowerToIr(LoweredPipelineStepKind.Filter)] Func<int, bool> predicate)
                    => throw new InvalidOperationException("not lowered");

                public StepPipeline<T> Where(LoweredPipelineStep step)
                {
                    _steps.Add(step);
                    return this;
                }

                public StepPipeline<T> Select(
                    Func<int, int> selector,
                    [IRBodyOf(nameof(selector))] IRFunc<int, int>? irSelector = null)
                {
                    _steps.Add((irSelector ?? throw new InvalidOperationException("not lowered")).Step);
                    return this;
                }

                public StepPipeline<T> Select(LoweredPipelineStep step)
                {
                    _steps.Add(step);
                    return this;
                }

                public StepPipeline<T> Configure()
                {
                    Where(value => true);
                    Select(value => value);
                    return this;
                }
            }
            """);

        var generated = GeneratedSource(result);

        Assert.Contains("LoweredPipelineStepKind.Filter", generated, StringComparison.Ordinal);
        Assert.Contains("CreateIRFunc()", generated, StringComparison.Ordinal);
        Assert.Contains("DotBoxDMergeableIrStepInterceptors", GeneratedHintNames(result), StringComparison.Ordinal);
    }
}
