namespace DotBoxD.Kernels.Tests.PluginAnalyzer.Core;

public sealed class PluginAnalyzerForbiddenApiEnumerableShuffleReachabilityTests
{
    [Fact]
    public async Task Reports_materialization_of_retained_source()
    {
        var diagnostics = await PluginAnalyzerCapacityTestHarness.AnalyzeAsync(
            Source(),
            "DotBoxDPluginAnalyzerEnumerableShuffleReachabilityTest");

        var diagnostic = Assert.Single(diagnostics.Where(diagnostic => diagnostic.Id == "DBXK001"));
        Assert.Contains("System.Linq.Enumerable.Shuffle", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    private static string Source()
        => """
            #nullable enable

            namespace Sample
            {
                using System.Collections.Generic;
                using System.Linq;
                using DotBoxD.Abstractions;
                using DotBoxD.Plugins;

                [Plugin("enumerable-shuffle-reachability")]
                public sealed class EnumerableShuffleKernel : IEventKernel<string>
                {
                    private readonly List<int> retained = new();

                    public bool ShouldHandle(string e, HookContext context) => true;

                    public void Handle(string e, HookContext context)
                    {
                        retained.Add(0);
                        _ = retained.Count;
                        _ = Enumerable.Shuffle(Enumerate()).GetEnumerator().MoveNext();
                    }

                    private IEnumerable<int> Enumerate()
                    {
                        foreach (var value in retained)
                        {
                            yield return value;
                        }
                    }
                }
            }
            """;
}
