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
        Assert.Contains(
            "this global::Sample.IBasePipeline<global::Sample.ProbeEvent> receiver",
            GeneratedSource(result),
            StringComparison.Ordinal);
        Assert.Contains("LoweredPipelineStepKind.Filter", GeneratedSource(result), StringComparison.Ordinal);
        Assert.Contains("DotBoxDMergeableIrStepInterceptors", GeneratedHintNames(result), StringComparison.Ordinal);
    }

    [Fact]
    public void Generator_rejects_a_concrete_receiver_with_only_an_explicit_interface_step_overload()
    {
        var result = RunGenerator("""
            using System;
            using DotBoxD.Abstractions;

            namespace Sample;

            public interface IExplicitPipeline<T>
            {
                IExplicitPipeline<T> Where(LoweredPipelineStep step);
            }

            public sealed class ConcretePipeline<T> : IExplicitPipeline<T>
            {
                public ConcretePipeline<T> Where(
                    [LowerToIr(LoweredPipelineStepKind.Filter)] Func<T, bool> predicate)
                    => this;

                IExplicitPipeline<T> IExplicitPipeline<T>.Where(LoweredPipelineStep step)
                    => this;
            }

            public static class Usage
            {
                public static ConcretePipeline<int> Configure(ConcretePipeline<int> pipeline)
                    => pipeline.Where(value => value > 0);
            }
            """);

        Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Id == "DBXK100");
        Assert.DoesNotContain(
            result.GeneratedTrees,
            tree => tree.FilePath.Contains("LoweredPipelineStep_", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("int Where(LoweredPipelineStep step);")]
    [InlineData("static IBasePipeline<T> Where(LoweredPipelineStep step) => throw new NotSupportedException();")]
    [InlineData("IBasePipeline<T> Where(ref LoweredPipelineStep step);")]
    public void Generator_rejects_inherited_step_overloads_that_the_interceptor_cannot_call(string stepOverload)
    {
        var result = RunGenerator($$"""
            using System;
            using DotBoxD.Abstractions;

            namespace Sample;

            public interface IBasePipeline<T>
            {
                IBasePipeline<T> Where(
                    [LowerToIr(LoweredPipelineStepKind.Filter)] Func<T, bool> predicate);

                {{stepOverload}}
            }

            public interface IDerivedPipeline<T> : IBasePipeline<T>;

            public static class Usage
            {
                public static IBasePipeline<int> Configure(IDerivedPipeline<int> pipeline)
                    => pipeline.Where(value => value > 0);
            }
            """);

        Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Id == "DBXK100");
        Assert.DoesNotContain(
            result.GeneratedTrees,
            tree => tree.FilePath.Contains("LoweredPipelineStep_", StringComparison.Ordinal));
    }

    [Fact]
    public void Generator_rejects_ambiguous_inherited_step_overloads()
    {
        var result = RunGenerator("""
            using System;
            using DotBoxD.Abstractions;

            namespace Sample;

            public interface ILeftPipeline<T>
            {
                IBasePipeline<T> Where(LoweredPipelineStep step);
            }

            public interface IRightPipeline<T>
            {
                IBasePipeline<T> Where(LoweredPipelineStep step);
            }

            public interface IBasePipeline<T> : ILeftPipeline<T>, IRightPipeline<T>
            {
                IBasePipeline<T> Where(
                    [LowerToIr(LoweredPipelineStepKind.Filter)] Func<T, bool> predicate);
            }

            public interface IDerivedPipeline<T> : IBasePipeline<T>;

            public static class Usage
            {
                public static IBasePipeline<int> Configure(IDerivedPipeline<int> pipeline)
                    => pipeline.Where(value => value > 0);
            }
            """);

        Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Id == "DBXK100");
        Assert.DoesNotContain(
            result.GeneratedTrees,
            tree => tree.FilePath.Contains("LoweredPipelineStep_", StringComparison.Ordinal));
    }
}
