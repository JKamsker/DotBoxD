namespace DotBoxD.Kernels.Tests.PluginAnalyzer.Generated;

public sealed partial class MergeableIrStepGeneratorTests
{
    [Theory]
    [InlineData("body")]
    [InlineData("body, 3")]
    public void Generator_leaves_a_call_with_a_hand_written_body_of_another_type_alone(string arguments)
    {
        var result = RunGeneratorAndAssertCompiles($$"""
            using System;
            using DotBoxD.Abstractions;

            namespace Sample;

            public sealed class CustomBody;

            public sealed class Pipeline
            {
                public Pipeline Where(
                    Func<int, string, bool> predicate,
                    [IRBodyOf(nameof(predicate))] CustomBody? body = null,
                    int limit = 0)
                    => this;
            }

            public static class Usage
            {
                public static Pipeline Configure(Pipeline pipeline, CustomBody body)
                    => pipeline.Where((value, text) => value > 0, {{arguments}});
            }
            """);

        Assert.DoesNotContain(result.Diagnostics, diagnostic => diagnostic.Id == "DBXK100");
    }

    [Theory]
    [InlineData("body", false)]
    [InlineData("(body)", false)]
    [InlineData("body!", false)]
    [InlineData("body: ((body!))", false)]
    [InlineData("null!", true)]
    [InlineData("default!", true)]
    public void Generator_only_replaces_an_omitted_body(string argument, bool lowered)
    {
        var result = RunGeneratorAndAssertCompiles($$"""
            #nullable enable
            using System;
            using DotBoxD.Abstractions;

            namespace Sample;

            public sealed class Pipeline
            {
                public Pipeline Where(
                    Func<int, bool> predicate,
                    [IRBodyOf(nameof(predicate))] IRFunc<int, bool>? body = null)
                    => this;
            }

            public static class Usage
            {
                public static Pipeline Configure(Pipeline pipeline, IRFunc<int, bool>? body)
                    => pipeline.Where(value => value > 0, {{argument}});
            }
            """);

        Assert.Equal(lowered, GeneratedHintNames(result).Contains("LoweredPipelineStep_", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("")]
    [InlineData(", cancellationToken: default")]
    public void Generator_leaves_a_hand_written_invocation_contract_alone(string arguments)
    {
        var result = RunGeneratorAndAssertCompiles($$"""
            using System;
            using System.Threading;
            using DotBoxD.Abstractions;

            namespace Sample;

            public sealed class Server
            {
                public int InvokeAsync(
                    Func<int, int> lambda,
                    [IRBodyOf(nameof(lambda))] IRInvocation<Func<int, int>, int>? invocation = null,
                    CancellationToken cancellationToken = default)
                    => 0;
            }

            public static class Usage
            {
                public static int Call(Server server) => server.InvokeAsync(value => value{{arguments}});
            }
            """);

        Assert.DoesNotContain(result.Diagnostics, diagnostic => diagnostic.Id == "DBXK100");
    }

    [Theory]
    [InlineData("public struct Pipeline", "public")]
    [InlineData("public sealed class Pipeline", "private")]
    public void Generator_diagnoses_calls_that_generated_code_cannot_make(string pipeline, string payloadAccess)
    {
        var result = RunGenerator($$"""
            using System;
            using DotBoxD.Abstractions;

            namespace Sample;

            public static class Usage
            {
                {{payloadAccess}} sealed record Payload(int Value);

                {{(payloadAccess == "private" ? pipeline.Replace("public", "private", StringComparison.Ordinal) : pipeline)}}
                {
                    public int Where(
                        Func<Payload, bool> predicate,
                        [IRBodyOf(nameof(predicate))] IRFunc<Payload, bool>? body = null) => 0;
                }

                private static int Call(Pipeline pipeline) => pipeline.Where(payload => payload.Value > 0);
            }
            """);

        Assert.Single(result.Diagnostics, diagnostic => diagnostic.Id == "DBXK100");
        Assert.DoesNotContain("LoweredPipelineStep_", GeneratedHintNames(result), StringComparison.Ordinal);
    }

    [Fact]
    public void Generator_lowers_a_body_for_an_internal_payload()
    {
        var result = RunGeneratorAndAssertCompiles("""
            using System;
            using DotBoxD.Abstractions;

            namespace Sample;

            internal sealed record Payload(int Value);

            internal sealed class Pipeline
            {
                public int Where(
                    Func<Payload, bool> predicate,
                    [IRBodyOf(nameof(predicate))] IRFunc<Payload, bool>? body = null) => 0;
            }

            internal static class Usage
            {
                public static int Call(Pipeline pipeline) => pipeline.Where(payload => payload.Value > 0);
            }
            """);

        Assert.Contains("LoweredPipelineStep_", GeneratedHintNames(result), StringComparison.Ordinal);
    }
}
