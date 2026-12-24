using Microsoft.CodeAnalysis;

namespace DotBoxD.Kernels.Tests.PluginAnalyzer.Generated;

public sealed partial class MergeableIrStepGeneratorTests
{
    [Fact]
    public void Generator_rejects_file_local_ir_body_payload_types_before_emitting_sources()
    {
        var result = RunGenerator(
            """
            using System;
            using DotBoxD.Abstractions;

            namespace Sample;

            file sealed record FileEvent(int Distance);

            public sealed class StepPipeline<T>
            {
                public StepPipeline<T> Where(
                    Func<T, bool> predicate,
                    [IRBodyOf(nameof(predicate))] IRFunc<T, bool>? irPredicate = null)
                    => this;
            }

            file static class Usage
            {
                public static StepPipeline<FileEvent> Configure(StepPipeline<FileEvent> pipeline)
                    => pipeline.Where(e => e.Distance >= 4);
            }
            """,
            out var outputCompilation,
            out _);

        var diagnostics = result.Diagnostics
            .Concat(outputCompilation.GetDiagnostics())
            .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .ToArray();

        Assert.Contains(diagnostics, diagnostic => diagnostic.Id == "DBXK100");
        Assert.DoesNotContain(diagnostics, diagnostic => diagnostic.Id == "CS0234");
        Assert.DoesNotContain(
            result.GeneratedTrees,
            tree => tree.FilePath.Contains("LoweredPipelineStep_", StringComparison.Ordinal));
        Assert.DoesNotContain(
            result.GeneratedTrees,
            tree => tree.FilePath.Contains("DotBoxDMergeableIrStepInterceptors", StringComparison.Ordinal));
    }
}
