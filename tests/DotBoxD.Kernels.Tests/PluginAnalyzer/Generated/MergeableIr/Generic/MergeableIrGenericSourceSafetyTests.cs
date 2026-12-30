using System.Globalization;

namespace DotBoxD.Kernels.Tests.PluginAnalyzer.Generated;

public sealed partial class MergeableIrStepGeneratorTests
{
    [Fact]
    public void Generator_escapes_generic_receiver_names_and_preserves_nullable_returns()
    {
        RunGeneratorAndAssertCompiles("""
            using System;
            using System.Collections.Generic;
            using DotBoxD.Abstractions;

            namespace Sample;

            public sealed class @event<T>
            {
                public List<int>? Where([LowerToIr(LoweredPipelineStepKind.Filter)] Func<T, bool> predicate) => [];
                public List<int>? Where(LoweredPipelineStep step) => [];
            }

            public static class Usage
            {
                public static List<int>? Configure(@event<int> pipeline) => pipeline.Where(value => value > 0);
            }
            """);
    }

    [Fact]
    public void Generator_handles_a_non_generic_nested_receiver_in_a_constructed_type()
    {
        RunGeneratorAndAssertCompiles("""
            using System;
            using DotBoxD.Abstractions;

            namespace Sample;

            public sealed class Outer<T>
            {
                public sealed class Pipeline
                {
                    public Pipeline Where([LowerToIr(LoweredPipelineStepKind.Filter)] Func<T, bool> predicate) => this;
                    public Pipeline Where(LoweredPipelineStep step) => this;
                }
            }

            public static class Usage
            {
                public static Outer<int>.Pipeline Configure(Outer<int>.Pipeline pipeline) => pipeline.Where(value => value > 0);
            }
            """);
    }

    [Fact]
    public void Generator_rejects_an_irfunc_target_inaccessible_to_its_interceptor()
    {
        var result = RunGenerator("""
            using System;
            using DotBoxD.Abstractions;

            namespace Sample;

            public sealed class Pipeline
            {
                private Pipeline Where(
                    Func<int, bool> predicate,
                    [IRBodyOf(nameof(predicate))] IRFunc<int, bool>? ir = null) => this;

                public Pipeline Configure() => Where(value => value > 0);
            }
            """);

        var diagnostic = Assert.Single(result.Diagnostics, candidate => candidate.Id == "DBXK100");
        Assert.Contains("must be accessible", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Fact]
    public void Generator_rejects_a_generic_base_step_hidden_by_a_derived_broader_overload()
    {
        var result = RunGenerator("""
            using System;
            using DotBoxD.Abstractions;

            namespace Sample;

            public abstract class Base<T>
            {
                public int Where(LoweredPipelineStep step) => 0;
            }

            public sealed class Pipeline<T> : Base<T>
            {
                public int Where([LowerToIr(LoweredPipelineStepKind.Filter)] Func<T, bool> predicate) => 0;
                public int Where(object value) => 0;
                public int Configure() => Where(value => true);
            }
            """);

        Assert.Single(result.Diagnostics, candidate => candidate.Id == "DBXK100");
    }

    [Fact]
    public void Generator_rewrites_allocated_names_inside_receiver_constraints()
    {
        RunGeneratorAndAssertCompiles("""
            using System;
            using DotBoxD.Abstractions;

            namespace Sample;

            public sealed class Pipeline<Span> where Span : IComparable<Span>
            {
                public Pipeline<Span> Where([LowerToIr(LoweredPipelineStepKind.Filter)] Func<Span, bool> predicate) => this;
                public Pipeline<Span> Where(LoweredPipelineStep step) => this;

                public Pipeline<Span> Configure() => Where(value => true);
            }
            """);
    }

    [Fact]
    public void Generator_rejects_constraints_that_reference_an_unavailable_caller_parameter()
    {
        var result = RunGenerator("""
            using System;
            using DotBoxD.Abstractions;

            namespace Sample;

            public interface IMarker<T>;

            public sealed class Pipeline<T>
            {
                public Pipeline<T> Where(
                    Func<T, bool> predicate,
                    [IRBodyOf(nameof(predicate))] IRFunc<T, bool>? ir = null) => this;
            }

            public static class Usage
            {
                public static Pipeline<T> Configure<T, U>(Pipeline<T> pipeline)
                    where T : IMarker<U>
                    => pipeline.Where(value => true);
            }
            """);

        var diagnostic = Assert.Single(result.Diagnostics, candidate => candidate.Id == "DBXK100");
        Assert.Contains("cannot be named", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Fact]
    public void Generator_rejects_an_open_generic_input_type()
    {
        var result = RunGenerator("""
            using System;
            using DotBoxD.Abstractions;

            namespace Sample;

            public sealed class Pipeline<T>
            {
                public Pipeline<T> Where([LowerToIr(LoweredPipelineStepKind.Filter)] Func<T, bool> predicate) => this;
                public Pipeline<T> Where(LoweredPipelineStep step) => this;
            }

            public static class Usage
            {
                public static Pipeline<T> Configure<T>(Pipeline<T> pipeline) => pipeline.Where(value => true);
            }
            """);

        var diagnostic = Assert.Single(result.Diagnostics, candidate => candidate.Id == "DBXK100");
        Assert.Contains("input type is not wire-eligible", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }
}
