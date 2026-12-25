namespace DotBoxD.Kernels.Tests.PluginAnalyzer.Generated;

public sealed partial class MergeableIrStepGeneratorTests
{
    private const string StepMembers = """
        public Pipeline<T> Where([LowerToIr(LoweredPipelineStepKind.Filter)] Func<T, bool> predicate) => this;
        public Pipeline<T> Where(LoweredPipelineStep step) => this;
        """;

    private const string BodyMembers = """
        public Pipeline<T> Where(Func<T, bool> predicate, [IRBodyOf(nameof(predicate))] IRFunc<T, bool>? body = null) => this;
        """;

    [Theory]
    [InlineData(StepMembers)]
    [InlineData(BodyMembers)]
    public void Interceptor_repeats_nullable_annotations(string members)
        => AssertLowered($$"""
            public sealed class Pipeline<T> { {{members}} }

            public static class Usage
            {
                public static object Call(Pipeline<string?> pipeline) => pipeline.Where(item => item == "a");
            }
            """);

    [Theory]
    [InlineData(StepMembers)]
    [InlineData(BodyMembers)]
    public void Interceptor_escapes_a_keyword_method_name(string members)
        => AssertLowered($$"""
            public sealed class Pipeline<T> { {{members.Replace("Where(", "@if(", StringComparison.Ordinal)}} }

            public static class Usage
            {
                public static object Call(Pipeline<int> pipeline) => pipeline.@if(item => item > 0);
            }
            """);

    [Theory]
    [InlineData(StepMembers)]
    [InlineData(BodyMembers)]
    public void Interceptor_cannot_use_a_type_parameter_of_the_caller(string members)
        => AssertDiagnosed($$"""
            public sealed class Outer<X> { public sealed class Pipeline<T> { {{members}} } }

            public static class Usage
            {
                public static object Call<X>(Outer<X>.Pipeline<int> pipeline) => pipeline.Where(item => item > 0);
            }
            """);

    [Fact]
    public void Interceptor_does_not_see_extensions_imported_by_the_caller()
        => AssertDiagnosed("""
            public sealed class Pipeline<T>
            {
                public Pipeline<T> Where([LowerToIr(LoweredPipelineStepKind.Filter)] Func<T, bool> predicate) => this;
            }

            public static class Usage
            {
                public static object Call(Pipeline<int> pipeline) => pipeline.Where(item => item > 0);
            }
            """, """
            namespace Imported
            {
                public static class Extensions
                {
                    extension<T>(Sample.Pipeline<T> pipeline)
                    {
                        public Sample.Pipeline<T> Where(LoweredPipelineStep step) => pipeline;
                    }
                }
            }
            """);

    [Theory]
    [InlineData("private Base<T> Where(object value) => this;")]
    [InlineData("private new Base<T> Where(LoweredPipelineStep step) => this;")]
    public void Interceptor_does_not_see_private_members_of_the_caller(string member)
        => AssertLowered($$"""
            public abstract class Base<T> { public Base<T> Where(LoweredPipelineStep step) => this; }

            public sealed class Pipeline<T> : Base<T>
            {
                public Base<T> Where([LowerToIr(LoweredPipelineStepKind.Filter)] Func<T, bool> predicate) => this;
                {{member}}
                public static object Call(Pipeline<int> pipeline) => pipeline.Where(item => item > 0);
            }
            """);

    [Fact]
    public void Requirements_of_the_returned_type_are_not_taken_over()
    {
        var generated = AssertLowered("""
            [System.Runtime.Versioning.SupportedOSPlatform("linux")]
            [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("no trim")]
            public sealed class Result;

            [System.Runtime.Versioning.SupportedOSPlatform("windows")]
            public sealed class Pipeline
            {
                public Result Where([LowerToIr(LoweredPipelineStepKind.Filter)] Func<int, bool> predicate) => null!;
                public Result Where(LoweredPipelineStep step) => null!;
            }

            public static class Usage
            {
                public static object Call(Pipeline pipeline) => pipeline.Where(item => item > 0);
            }
            """);

        Assert.DoesNotContain("RequiresUnreferencedCode", generated, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("[System.Diagnostics.CodeAnalysis.Experimental(\"EXP1\")]", "")]
    [InlineData("", "[System.Diagnostics.CodeAnalysis.Experimental(\"EXP1\")]")]
    public void Experimental_containers_and_overloads_are_carried_over(string container, string overload)
        => AssertLowered($$"""
            {{container}} public static class Outer
            {
                public sealed class Pipeline
                {
                    public int Where([LowerToIr(LoweredPipelineStepKind.Filter)] Func<int, bool> predicate) => 0;
                    {{overload}} public int Where(LoweredPipelineStep step) => 0;
                }
            }

            public static class Usage
            {
                public static int Call(Outer.Pipeline pipeline) => pipeline.Where(item => item > 0);
            }
            """);

    [Theory]
    [InlineData("[Obsolete(\"\", error: true)]", "")]
    [InlineData("", "[Obsolete(\"\", error: true)]")]
    public void Error_obsolete_pipelines_and_methods_are_diagnosed(string pipeline, string method)
        => AssertDiagnosed($$"""
            {{pipeline}} public sealed class Pipeline
            {
                {{method}} public int Where(Func<int, bool> predicate, [IRBodyOf(nameof(predicate))] IRFunc<int, bool>? body = null) => 0;
            }

            public static class Usage
            {
                [Obsolete] public static int Call(Pipeline pipeline) => pipeline.Where(item => item > 0);
            }
            """);

    private static string AssertLowered(string declarations)
    {
        var result = RunGeneratorAndAssertCompiles(BoundarySource(declarations, ""));
        Assert.Contains("DotBoxDMergeableIrStepInterceptors", GeneratedHintNames(result), StringComparison.Ordinal);
        return GeneratedSource(result);
    }

    private static void AssertDiagnosed(string declarations, string imported = "")
    {
        var result = RunGenerator(BoundarySource(declarations, imported));
        Assert.Single(result.Diagnostics, diagnostic => diagnostic.Id == "DBXK100");
        Assert.DoesNotContain("LoweredPipelineStep_", GeneratedHintNames(result), StringComparison.Ordinal);
    }

    private static string BoundarySource(string declarations, string imported) => $$"""
        #nullable enable
        #pragma warning disable EXP1
        using System;
        using DotBoxD.Abstractions;
        {{(imported.Length > 0 ? "using Imported;" : "")}}

        namespace Sample
        {
            {{declarations}}
        }

        {{imported}}
        """;
}
