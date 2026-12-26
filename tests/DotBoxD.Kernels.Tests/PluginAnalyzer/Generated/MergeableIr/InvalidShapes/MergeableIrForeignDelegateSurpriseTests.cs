using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace DotBoxD.Kernels.Tests.PluginAnalyzer.Generated;

public sealed partial class MergeableIrStepGeneratorTests
{
    [Fact]
    public void LowerToIr_named_system_func_from_an_extern_alias_preserves_delegate_identity_or_fails_closed()
    {
        var foreignFunc = CompileForeignFuncAssembly();
        var result = RunGenerator(
            """
            extern alias Foreign;

            using DotBoxD.Abstractions;
            using DotBoxD.Kernels;

            namespace Sample;

            public sealed class Pipeline<T>
            {
                public Pipeline<T> Where(
                    [LowerToIr(LoweredPipelineStepKind.Filter)] Foreign::System.Func<T, bool> predicate)
                    => throw new System.InvalidOperationException("not lowered");

                public Pipeline<T> Where(LoweredPipelineStep step) => this;
            }

            public static class Usage
            {
                public static Pipeline<int> Configure(Pipeline<int> pipeline)
                    => pipeline.Where(value => value > 0);
            }
            """,
            [MetadataReference.CreateFromImage(
                foreignFunc,
                MetadataReferenceProperties.Assembly.WithAliases(["Foreign"]))],
            out var outputCompilation,
            out _);

        var focusedDiagnostic = result.Diagnostics.Any(diagnostic => diagnostic.Id == "DBXK100");
        var emitErrors = outputCompilation.Emit(Stream.Null).Diagnostics
            .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .ToArray();

        Assert.True(
            focusedDiagnostic || emitErrors.Length == 0,
            $"Expected DBXK100 or compilable generated output, but emit failed with:{Environment.NewLine}"
            + string.Join(Environment.NewLine, emitErrors.Select(diagnostic => diagnostic.ToString())));
    }

    private static ImmutableArray<byte> CompileForeignFuncAssembly()
    {
        var compilation = CSharpCompilation.Create(
            "ForeignFunc",
            [CSharpSyntaxTree.ParseText(
                "namespace System { public delegate TResult Func<T, TResult>(T value); }",
                CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Preview))],
            TrustedPlatformReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        using var stream = new MemoryStream();
        var emit = compilation.Emit(stream);
        Assert.DoesNotContain(emit.Diagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        return stream.ToArray().ToImmutableArray();
    }
}
