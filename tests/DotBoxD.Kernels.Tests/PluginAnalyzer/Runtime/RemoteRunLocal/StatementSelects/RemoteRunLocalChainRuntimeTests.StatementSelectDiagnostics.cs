namespace DotBoxD.Kernels.Tests.PluginAnalyzer.Runtime;

public sealed partial class RemoteRunLocalChainRuntimeTests
{
    [Theory]
    [InlineData("(e, ctx) => { if (e.Boss) { return 1; } return 2; }", "must return once, as its last statement")]
    [InlineData("(e, ctx) => { var sum = 0; foreach (var id in e.MonsterIds) { sum += id + offset; } return sum; }",
        "cannot capture 'offset'")]
    [InlineData("async e => { var sum = 0; foreach (var id in e.MonsterIds) { sum += id; } return sum; }",
        "takes the element and the context")]
    [InlineData("(e, ctx) => { var zones = new List<string>(); var same = zones; same.Add(e.Zone); return zones; }",
        "unaliased local")]
    [InlineData("(e, ctx) => { ctx.Host<IAsyncTags>().GetValueAsync(e.Zone); return e.Distance; }", "must await")]
    [InlineData("(e, ctx) => { var value = ctx.Host<IAsyncTags>().GetValueAsync(e.Zone); return e.Distance; }", "must await")]
    [InlineData("async (e, ctx) => { return ctx.Host<IAsyncTags>().GetValueAsync(e.Zone); }", "must await")]
    public void A_select_body_that_cannot_run_on_the_server_says_why(string select, string reason)
    {
        var source = HostPrelude.Replace("using System;", "using System;\nusing System.Collections.Generic;") + $$"""

            public interface IAsyncTags
            {
                [HostBinding("host.probe.getValue", "probe.read.value", SandboxEffect.Cpu | SandboxEffect.HostStateRead)]
                System.Threading.Tasks.ValueTask<int> GetValueAsync(string id);
            }

            public static class BrokenSelectUsage
            {
                public static void Configure(RemoteHookRegistry hooks, int offset)
                    => hooks.On<Ev.EncounterEvent>()
                        .Select({{select}})
                        .RunLocal((value, ctx) => { });
            }
            """;

        var diagnostic = Assert.Single(ChainGeneratorDiagnostics(source), static d => d.Id == "DBXK111");
        Assert.Contains(reason, diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_where_with_statements_points_to_select()
    {
        const string source = HostPrelude + """

            public static class StatementWhereUsage
            {
                public static void Configure(RemoteHookRegistry hooks)
                    => hooks.On<Ev.EncounterEvent>()
                        .Where(e => { var near = e.Distance < 4; return near; })
                        .RunLocal((e, ctx) => { });
            }
            """;

        var diagnostic = Assert.Single(ChainGeneratorDiagnostics(source), static d => d.Id == "DBXK111");
        Assert.Contains("in a Select before it", diagnostic.GetMessage(), StringComparison.Ordinal);
    }
}
