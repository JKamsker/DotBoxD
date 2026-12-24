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
}
