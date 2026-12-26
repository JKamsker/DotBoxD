using DotBoxD.Plugins.Analyzer.Analysis;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace DotBoxD.Kernels.Tests.PluginAnalyzer.Runtime;

public sealed partial class GeneratedRemoteHookChainFallbackTests
{
    // The generated registry type does not exist yet while the generator runs, so the chain's lambda parameters
    // bind to error types and the record constructor has no resolved symbol. The projection must still lower.
    [Fact]
    public void Same_compilation_generated_subscription_registry_lowers_record_projection_for_RunLocal()
    {
        var result = RunGenerator(GeneratedServerSource + """

            namespace ChainSample.Plugin
            {
            public sealed record CalmSighting(string MonsterId, int Distance);

            public static class RecordProjectionUsage
            {
                public static void Configure(BetaPluginServer server, global::System.Action<CalmSighting> observe)
                    => server.Subscriptions.On<global::DotBoxD.Kernels.Tests.PluginAnalyzer.Runtime.ChainAggroEvent>()
                        .Where(e => e.Distance <= 5)
                        .Select(e => new CalmSighting(e.MonsterId, e.Distance))
                        .RunLocal(sighting => observe(sighting));
            }
            }
            """);
        var generated = string.Join("\n", GeneratedSources(result));

        Assert.Contains("\"record.new\"", generated, StringComparison.Ordinal);
        Assert.Contains("global::ChainSample.Plugin.CalmSighting", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void Same_compilation_generated_hook_registry_lowers_named_argument_record_projection_for_RunLocal()
    {
        var result = RunGenerator(GeneratedServerSource + """

            namespace ChainSample.Plugin
            {
            public sealed record CalmTarget(string MonsterId, int Distance);

            public static class NamedRecordProjectionUsage
            {
                public static void Configure(AlphaPluginServer server, global::System.Action<CalmTarget> observe)
                    => server.Hooks.On<global::DotBoxD.Kernels.Tests.PluginAnalyzer.Runtime.ChainAggroEvent>()
                        .Select(e => new CalmTarget(MonsterId: e.MonsterId, Distance: e.Distance + 1))
                        .RunLocal(target => observe(target));
            }
            }
            """);
        var generated = string.Join("\n", GeneratedSources(result));

        Assert.Contains("\"record.new\"", generated, StringComparison.Ordinal);
        Assert.Contains("global::ChainSample.Plugin.CalmTarget", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void Same_compilation_generated_registry_record_projection_with_mismatched_field_types_fails_closed()
    {
        var compilation = CreateCompilation(GeneratedServerSource + """

            namespace ChainSample.Plugin
            {
            public sealed record SwappedSighting(int Distance, string MonsterId);

            public static class SwappedProjectionUsage
            {
                public static void Configure(BetaPluginServer server, global::System.Action<SwappedSighting> observe)
                    => server.Subscriptions.On<global::DotBoxD.Kernels.Tests.PluginAnalyzer.Runtime.ChainAggroEvent>()
                        .Select(e => new SwappedSighting(e.MonsterId, e.Distance))
                        .RunLocal(sighting => observe(sighting));
            }
            }
            """);
        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            [new PluginPackageGenerator().AsSourceGenerator()],
            parseOptions: ParseOptions);

        driver.RunGeneratorsAndUpdateCompilation(compilation, out _, out var diagnostics);

        Assert.Contains(diagnostics, d => d.Id == "DBXK111" && d.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void Same_compilation_generated_registry_declares_nested_event_capabilities()
    {
        var result = RunGenerator(GeneratedServerSource + """

            namespace ChainSample.Plugin
            {
            public sealed record GuardedSighting(
                string Zone,
                global::DotBoxD.Kernels.Tests.PluginAnalyzer.Runtime.GuardedMonster Monster);

            public static class GuardedProjectionUsage
            {
                public static void Configure(BetaPluginServer server, global::System.Action<GuardedSighting> observe)
                    => server.Subscriptions.On<global::DotBoxD.Kernels.Tests.PluginAnalyzer.Runtime.GuardedNestedEvent>()
                        .Select(e => new GuardedSighting(e.Zone, e.Monster))
                        .RunLocal(sighting => observe(sighting));
            }
            }
            """);

        Assert.Contains(
            "RequiredCapabilities = [\"event.read.health\", \"event.read.secret\"]",
            string.Join("\n", GeneratedSources(result)),
            StringComparison.Ordinal);
    }
}
