namespace DotBoxD.Kernels.Tests.PluginAnalyzer.Generated;

public sealed partial class MergeableIrStepGeneratorTests
{
    private const string BothOverridden = """
        public abstract class Base<T>
        {
            public abstract Base<T> Where([LowerToIr(LoweredPipelineStepKind.Filter)] Func<T, bool> predicate);
            public abstract Base<T> Where(LoweredPipelineStep step);
        }

        public sealed class Pipeline<T> : Base<T>
        {
            public override Base<T> Where([LowerToIr(LoweredPipelineStepKind.Filter)] Func<T, bool> predicate) => this;
            public override Base<T> Where(LoweredPipelineStep step) => this;
        }
        """;

    private const string StepOverridden = """
        public abstract class Base<T>
        {
            public abstract Base<T> Where(LoweredPipelineStep step);
        }

        public sealed class Pipeline<T> : Base<T>
        {
            public Base<T> Where([LowerToIr(LoweredPipelineStepKind.Filter)] Func<T, bool> predicate) => this;
            public override Base<T> Where(LoweredPipelineStep step) => this;
        }
        """;

    private const string InterfaceRedeclared = """
        public interface Base<T>
        {
            Base<T> Where([LowerToIr(LoweredPipelineStepKind.Filter)] Func<T, bool> predicate);
            Base<T> Where(LoweredPipelineStep step);
        }

        public interface Pipeline<T> : Base<T>
        {
            new Pipeline<T> Where([LowerToIr(LoweredPipelineStepKind.Filter)] Func<T, bool> predicate);
            new Pipeline<T> Where(LoweredPipelineStep step);
        }
        """;

    private const string IncompatibleRedeclaration = """
        public abstract class Base<T>
        {
            public Base<T> Where(LoweredPipelineStep step) => this;
        }

        public sealed class Pipeline<T> : Base<T>
        {
            public Base<T> Where([LowerToIr(LoweredPipelineStepKind.Filter)] Func<T, bool> predicate) => this;
            public new int Where(LoweredPipelineStep step) => 0;
        }
        """;

    private const string HiddenByBroaderOverload = """
        public abstract class Base<T>
        {
            public Base<T> Where(LoweredPipelineStep step) => this;
        }

        public sealed class Pipeline<T> : Base<T>
        {
            public Base<T> Where([LowerToIr(LoweredPipelineStepKind.Filter)] Func<T, bool> predicate) => this;
            public Base<T> Where(object value) => this;
        }
        """;

    [Theory]
    [InlineData(BothOverridden)]
    [InlineData(StepOverridden)]
    [InlineData(InterfaceRedeclared)]
    public void Generator_binds_the_most_derived_step_overload(string declarations)
    {
        var result = RunGeneratorAndAssertCompiles(HiddenOverloadSource(declarations));

        Assert.DoesNotContain(result.Diagnostics, diagnostic => diagnostic.Id == "DBXK100");
        Assert.Contains("DotBoxDMergeableIrStepInterceptors", GeneratedHintNames(result), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(IncompatibleRedeclaration)]
    [InlineData(HiddenByBroaderOverload)]
    public void Generator_rejects_a_step_overload_that_the_call_does_not_bind_to(string declarations)
    {
        var result = RunGenerator(HiddenOverloadSource(declarations));

        Assert.Single(result.Diagnostics, diagnostic => diagnostic.Id == "DBXK100");
    }

    [Theory]
    [InlineData("private")]
    [InlineData("[Obsolete(\"\", error: true)] public")]
    public void Generator_rejects_a_step_overload_that_generated_code_cannot_call(string modifiers)
    {
        var result = RunGenerator(HiddenOverloadSource($$"""
            public abstract class Base<T>;

            public sealed class Pipeline<T> : Base<T>
            {
                public Base<T> Where([LowerToIr(LoweredPipelineStepKind.Filter)] Func<T, bool> predicate) => this;
                {{modifiers}} Base<T> Where(LoweredPipelineStep step) => this;
            }
            """));

        Assert.Single(result.Diagnostics, diagnostic => diagnostic.Id == "DBXK100");
    }

    [Theory]
    [InlineData("[Experimental(\"EXP1\")]", "")]
    [InlineData("", "[Experimental(\"EXP1\")]")]
    public void Generator_carries_experimental_metadata_of_the_declaring_and_returned_types(string declaring, string returned)
    {
        RunGeneratorAndAssertCompiles($$"""
            #pragma warning disable EXP1
            using System;
            using System.Diagnostics.CodeAnalysis;
            using DotBoxD.Abstractions;

            namespace Sample;

            {{returned}} public sealed class Result;

            {{declaring}} public abstract class Base<T>
            {
                public Result Where([LowerToIr(LoweredPipelineStepKind.Filter)] Func<T, bool> predicate) => new();
                public Result Where(LoweredPipelineStep step) => new();
            }

            public sealed class Pipeline<T> : Base<T>;

            public static class Usage
            {
                public static object Configure(Pipeline<int> pipeline) => pipeline.Where(item => item > 0);
            }
            """);
    }

    private static string HiddenOverloadSource(string declarations) => $$"""
        using System;
        using DotBoxD.Abstractions;

        namespace Sample;

        public sealed record ProbeEvent(int Distance);

        {{declarations}}

        public static class Usage
        {
            public static Base<ProbeEvent> Configure(Pipeline<ProbeEvent> pipeline)
                => pipeline.Where(item => item.Distance > 0);
        }
        """;
}
