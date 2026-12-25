using Microsoft.CodeAnalysis;

namespace DotBoxD.Kernels.Tests.PluginAnalyzer.Generated;

public sealed partial class MergeableIrStepGeneratorTests
{
    [Fact]
    public void LowerToIr_in_parameter_preserves_passing_mode_or_fails_closed()
    {
        var result = RunGenerator(
            """
            using System;
            using DotBoxD.Abstractions;
            using DotBoxD.Kernels;

            namespace Sample;

            public sealed record ProbeEvent(int Distance);

            public sealed class StepPipeline<T>
            {
                public StepPipeline<T> Where(
                    [LowerToIr(LoweredPipelineStepKind.Filter)] in Func<T, bool> predicate)
                    => throw new InvalidOperationException("not lowered");

                public StepPipeline<T> Where(LoweredPipelineStep step)
                    => this;
            }

            public static class Usage
            {
                public static StepPipeline<ProbeEvent> Configure(StepPipeline<ProbeEvent> pipeline)
                    => pipeline.Where(e => e.Distance > 0);
            }
            """,
            out var outputCompilation,
            out var compilationDiagnostics);

        Assert.Empty(compilationDiagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));

        var hasFocusedDiagnostic = result.Diagnostics.Any(diagnostic => diagnostic.Id == "DBXK100");
        var hasInterceptor = result.GeneratedTrees.Any(
            tree => tree.FilePath.Contains("DotBoxDMergeableIrStepInterceptors", StringComparison.Ordinal));
        var hasEmitErrors = outputCompilation.Emit(Stream.Null).Diagnostics
            .Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);

        Assert.True(
            !hasEmitErrors || (hasFocusedDiagnostic && !hasInterceptor),
            "The in parameter must be preserved by the interceptor or rejected with DBXK100 before interceptor emission.");
    }
}
