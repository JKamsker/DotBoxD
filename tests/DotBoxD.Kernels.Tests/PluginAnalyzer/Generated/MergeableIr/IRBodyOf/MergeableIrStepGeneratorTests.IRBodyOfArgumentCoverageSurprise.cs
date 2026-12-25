namespace DotBoxD.Kernels.Tests.PluginAnalyzer.Generated;

public sealed partial class MergeableIrStepGeneratorTests
{
    [Fact]
    public void Generator_leaves_explicit_manual_ir_argument_alone_with_extra_optional_parameter()
    {
        var result = RunGeneratorAndAssertCompiles("""
            using System;
            using DotBoxD.Abstractions;
            using DotBoxD.Kernels;
            using DotBoxD.Kernels.Model;
            using DotBoxD.Kernels.Sandbox;

            namespace Sample;

            public sealed record ProbeEvent(int Distance);

            public sealed class StepPipeline<T>
            {
                public StepPipeline<T> Where(
                    Func<T, bool> predicate,
                    int limit = 1,
                    [IRBodyOf(nameof(predicate))] IRFunc<T, bool>? irPredicate = null)
                    => this;
            }

            public static class Manual
            {
                public static IRFunc<ProbeEvent, bool> AlwaysTrue()
                    => IRFunc<ProbeEvent, bool>.FromStep(new LoweredPipelineStep(
                        LoweredPipelineStepKind.Filter,
                        "record",
                        "bool",
                        Array.Empty<Parameter>(),
                        Array.Empty<Statement>(),
                        new LiteralExpression(SandboxValue.FromBool(true), new SourceSpan(1, 1)),
                        Array.Empty<string>(),
                        Array.Empty<string>()));
            }

            public static class Usage
            {
                public static StepPipeline<ProbeEvent> Configure(StepPipeline<ProbeEvent> pipeline)
                    => pipeline.Where(e => e.Distance > 0, irPredicate: Manual.AlwaysTrue());
            }
            """);

        Assert.DoesNotContain(
            result.GeneratedTrees,
            tree => tree.FilePath.Contains("LoweredPipelineStep_", StringComparison.Ordinal));
    }

    [Fact]
    public void Generator_diagnoses_ir_body_method_when_all_arguments_are_supplied()
    {
        var result = RunGenerator("""
            using System;
            using DotBoxD.Abstractions;
            using DotBoxD.Kernels;

            namespace Sample;

            public sealed record ProbeEvent([property: Capability("probe.read.distance")] int Distance);

            public sealed class StepPipeline<T>
            {
                public StepPipeline<T> Where(
                    Func<T, bool> predicate,
                    int limit = 1,
                    [IRBodyOf(nameof(predicate))] IRFunc<T, bool>? irPredicate = null)
                    => this;
            }

            public static class Usage
            {
                public static StepPipeline<ProbeEvent> Configure(StepPipeline<ProbeEvent> pipeline)
                    => pipeline.Where(e => e.Distance > 0, 1, null);
            }
            """);

        Assert.Single(result.Diagnostics, diagnostic => diagnostic.Id == "DBXK100");
        Assert.DoesNotContain(
            result.GeneratedTrees,
            tree => tree.FilePath.Contains("LoweredPipelineStep_", StringComparison.Ordinal));
    }

    [Fact]
    public void Generator_leaves_manual_ir_argument_alone_after_named_source_argument()
    {
        var result = RunGeneratorAndAssertCompiles("""
            using System;
            using DotBoxD.Abstractions;
            using DotBoxD.Kernels;
            using DotBoxD.Kernels.Model;
            using DotBoxD.Kernels.Sandbox;

            namespace Sample;

            public sealed record ProbeEvent(int Distance);

            public sealed class StepPipeline<T>
            {
                public StepPipeline<T> Where(
                    Func<T, bool> predicate,
                    int limit = 1,
                    [IRBodyOf(nameof(predicate))] IRFunc<T, bool>? irPredicate = null)
                    => this;
            }

            public static class Manual
            {
                public static IRFunc<ProbeEvent, bool> AlwaysTrue()
                    => IRFunc<ProbeEvent, bool>.FromStep(new LoweredPipelineStep(
                        LoweredPipelineStepKind.Filter,
                        "record",
                        "bool",
                        Array.Empty<Parameter>(),
                        Array.Empty<Statement>(),
                        new LiteralExpression(SandboxValue.FromBool(true), new SourceSpan(1, 1)),
                        Array.Empty<string>(),
                        Array.Empty<string>()));
            }

            public static class Usage
            {
                public static StepPipeline<ProbeEvent> Configure(StepPipeline<ProbeEvent> pipeline)
                    => pipeline.Where(predicate: e => e.Distance > 0, 1, Manual.AlwaysTrue());
            }
            """);

        Assert.DoesNotContain(
            result.GeneratedTrees,
            tree => tree.FilePath.Contains("LoweredPipelineStep_", StringComparison.Ordinal));
    }

    [Fact]
    public void Generator_diagnoses_default_ir_argument_after_named_source_argument()
    {
        var result = RunGenerator("""
            using System;
            using DotBoxD.Abstractions;
            using DotBoxD.Kernels;

            namespace Sample;

            public sealed record ProbeEvent([property: Capability("probe.read.distance")] int Distance);

            public sealed class StepPipeline<T>
            {
                public StepPipeline<T> Where(
                    Func<T, bool> predicate,
                    [IRBodyOf(nameof(predicate))] IRFunc<T, bool>? irPredicate = null,
                    int limit = 1)
                    => this;
            }

            public static class Usage
            {
                public static StepPipeline<ProbeEvent> Configure(StepPipeline<ProbeEvent> pipeline)
                    => pipeline.Where(predicate: e => e.Distance > 0, null, 1);
            }
            """);

        Assert.Single(result.Diagnostics, diagnostic => diagnostic.Id == "DBXK100");
        Assert.DoesNotContain(
            result.GeneratedTrees,
            tree => tree.FilePath.Contains("LoweredPipelineStep_", StringComparison.Ordinal));
    }
}
