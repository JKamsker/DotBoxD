using Microsoft.CodeAnalysis;

namespace DotBoxD.Kernels.Tests.PluginAnalyzer.Generated;

public sealed partial class MergeableIrStepGeneratorTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Null_conditional_marked_call_is_lowered_or_rejected_before_runtime(bool usesIrBodyOf)
    {
        var methodDeclaration = usesIrBodyOf
            ? """
                public StepPipeline<T> Where(
                    Func<T, bool> predicate,
                    [IRBodyOf(nameof(predicate))] IRFunc<T, bool>? irPredicate = null)
                    => irPredicate is null
                        ? throw new InvalidOperationException("not lowered")
                        : this;
                """
            : """
                public StepPipeline<T> Where(
                    [LowerToIr(LoweredPipelineStepKind.Filter)] Func<T, bool> predicate)
                    => throw new InvalidOperationException("not lowered");

                public StepPipeline<T> Where(LoweredPipelineStep step) => this;
                """;

        var result = RunGenerator(
            $$"""
            using System;
            using DotBoxD.Abstractions;
            using DotBoxD.Kernels;

            namespace Sample;

            public sealed record ProbeEvent(int Distance);

            public sealed class StepPipeline<T>
            {
                {{methodDeclaration}}
            }

            public static class Usage
            {
                public static StepPipeline<ProbeEvent>? Configure(StepPipeline<ProbeEvent>? pipeline)
                    => pipeline?.Where(e => e.Distance > 0);
            }
            """,
            out var outputCompilation,
            out _);

        var hasDiagnostic = result.Diagnostics.Any(diagnostic => diagnostic.Id == "DBXK100");
        var hasLoweredOutput = result.GeneratedTrees.Any(
            tree => tree.FilePath.Contains("LoweredPipelineStep_", StringComparison.Ordinal)) &&
            result.GeneratedTrees.Any(
                tree => tree.FilePath.Contains("DotBoxDMergeableIrStepInterceptors", StringComparison.Ordinal));
        var compilationHasErrors = outputCompilation.GetDiagnostics().Any(
            diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);

        Assert.True(
            hasDiagnostic || (hasLoweredOutput && !compilationHasErrors),
            "A null-conditional marked call must be lowered into compilable output or rejected with DBXK100.");
        Assert.False(hasDiagnostic && hasLoweredOutput);
    }
}
