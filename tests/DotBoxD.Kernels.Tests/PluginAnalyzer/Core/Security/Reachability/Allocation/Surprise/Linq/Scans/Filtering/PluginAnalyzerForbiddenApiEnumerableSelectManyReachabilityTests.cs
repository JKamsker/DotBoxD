namespace DotBoxD.Kernels.Tests.PluginAnalyzer.Core;

public sealed class PluginAnalyzerForbiddenApiEnumerableSelectManyReachabilityTests
{
    [Fact]
    public async Task Reports_retained_linked_list_scan_via_static_enumerable_select_many()
    {
        var diagnostics = await PluginAnalyzerCapacityTestHarness.AnalyzeAsync(
            Source("return Retained.SelectMany(static _ => Enumerable.Empty<int>()).GetEnumerator().MoveNext();"),
            "DotBoxDPluginAnalyzerEnumerableSelectManyReachabilityTest");

        var diagnostic = Assert.Single(diagnostics.Where(diagnostic => diagnostic.Id == "DBXK001"));
        Assert.Contains("System.Linq.Enumerable.SelectMany", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Does_not_report_bounded_linked_list_add_last_and_count_control()
    {
        var diagnostics = await PluginAnalyzerCapacityTestHarness.AnalyzeAsync(
            Source("return Retained.Count > 0;"),
            "DotBoxDPluginAnalyzerEnumerableSelectManyBoundedControlTest");

        Assert.DoesNotContain(diagnostics, diagnostic => diagnostic.Id == "DBXK001");
    }

    private static string Source(string returnStatement)
        => $$"""
            #nullable enable

            namespace Sample
            {
                using System.Collections.Generic;
                using System.Linq;
                using DotBoxD.Abstractions;
                using DotBoxD.Plugins;

                [Plugin("enumerable-select-many-reachability")]
                public sealed class EnumerableSelectManyKernel : IEventKernel<string>
                {
                    private readonly LinkedList<int> Retained = new();

                    public bool ShouldHandle(string e, HookContext context)
                    {
                        Retained.AddLast(e.Length);
                        {{returnStatement}}
                    }

                    public void Handle(string e, HookContext context) { }
                }
            }
            """;
}
