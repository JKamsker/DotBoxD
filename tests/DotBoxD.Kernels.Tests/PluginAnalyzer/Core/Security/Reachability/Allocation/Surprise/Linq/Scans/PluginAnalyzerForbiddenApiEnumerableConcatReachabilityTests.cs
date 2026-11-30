namespace DotBoxD.Kernels.Tests.PluginAnalyzer.Core;

public sealed class PluginAnalyzerForbiddenApiEnumerableConcatReachabilityTests
{
    [Fact]
    public async Task Reports_retained_concat_chain_scan_in_reachable_event_handler()
    {
        var diagnostics = await PluginAnalyzerCapacityTestHarness.AnalyzeAsync(
            Source(
                "private IEnumerable<int> Retained = Enumerable.Empty<int>();",
                "Retained = Retained.Concat(Enumerable.Empty<int>());\nreturn Retained.GetEnumerator().MoveNext();"),
            "DotBoxDPluginAnalyzerEnumerableConcatReachabilityTest");

        var diagnostic = Assert.Single(diagnostics.Where(diagnostic => diagnostic.Id == "DBXK001"));
        Assert.Contains("System.Linq.Enumerable.Concat", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Does_not_report_bounded_list_add_and_count_control()
    {
        var diagnostics = await PluginAnalyzerCapacityTestHarness.AnalyzeAsync(
            Source(
                "private readonly List<int> Retained = new();",
                "Retained.Add(e.Length);\nreturn Retained.Count > 0;"),
            "DotBoxDPluginAnalyzerEnumerableConcatBoundedControlReachabilityTest");

        Assert.DoesNotContain(diagnostics, diagnostic => diagnostic.Id == "DBXK001");
    }

    private static string Source(string retainedMember, string handlerBody)
        => $$"""
            #nullable enable

            namespace Sample
            {
                using System.Collections.Generic;
                using System.Linq;
                using DotBoxD.Abstractions;
                using DotBoxD.Plugins;

                [Plugin("enumerable-concat-reachability")]
                public sealed class EnumerableConcatKernel : IEventKernel<string>
                {
                    {{retainedMember}}

                    public bool ShouldHandle(string e, HookContext context)
                    {
                        {{handlerBody}}
                    }

                    public void Handle(string e, HookContext context) { }
                }
            }
            """;
}
