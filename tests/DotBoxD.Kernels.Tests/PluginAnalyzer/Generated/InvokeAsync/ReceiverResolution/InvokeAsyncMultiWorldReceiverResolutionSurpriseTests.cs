using DotBoxD.Plugins;
using DotBoxD.Plugins.Analyzer.Analysis;
using DotBoxD.Services.Attributes;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace DotBoxD.Kernels.Tests.PluginAnalyzer.Generated;

public sealed class InvokeAsyncMultiWorldReceiverResolutionSurpriseTests
{
    [Theory]
    [InlineData("IPluginServer<IAlphaWorld>, IPluginServer<IBetaWorld>")]
    [InlineData("IPluginServer<IBetaWorld>, IPluginServer<IAlphaWorld>")]
    [InlineData("IPluginServer<IBetaWorld>")]
    public void Generated_server_receiver_uses_the_world_bound_by_InvokeAsync(
        string pluginServerInterfaces)
    {
        var (result, diagnostics) = RunGenerator(UsageSource(pluginServerInterfaces));
        var generatedSource = string.Join("\n", result.GeneratedTrees.Select(tree => tree.ToString()));

        Assert.DoesNotContain(diagnostics, diagnostic => diagnostic.Id == "CS9144");
        Assert.DoesNotContain(diagnostics, diagnostic => diagnostic.Id == "DBXK100");
        Assert.Contains("IPluginServer<global::Sample.IBetaWorld>", generatedSource, StringComparison.Ordinal);
        Assert.DoesNotContain("IPluginServer<global::Sample.IAlphaWorld>", generatedSource, StringComparison.Ordinal);
        Assert.Contains("AnonymousInvokeAsync", generatedSource, StringComparison.Ordinal);
    }

    private static (GeneratorDriverRunResult Result, IReadOnlyList<Diagnostic> Diagnostics) RunGenerator(string source)
    {
        var parseOptions = CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Preview).WithFeatures(
            [new KeyValuePair<string, string>("InterceptorsNamespaces", "DotBoxD.Plugins.Generated")]);
        var compilation = CSharpCompilation.Create(
            "InvokeAsyncMultiWorldReceiverResolution",
            [CSharpSyntaxTree.ParseText(source, parseOptions)],
            TrustedPlatformReferences()
                .Append(MetadataReference.CreateFromFile(typeof(PluginAttribute).Assembly.Location))
                .Append(MetadataReference.CreateFromFile(typeof(PluginPackage).Assembly.Location))
                .Append(MetadataReference.CreateFromFile(typeof(SandboxModule).Assembly.Location))
                .Append(MetadataReference.CreateFromFile(typeof(RpcServiceAttribute).Assembly.Location)),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            [new PluginPackageGenerator().AsSourceGenerator()],
            parseOptions: parseOptions);
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var outputCompilation, out var generatorDiagnostics);
        var diagnostics = generatorDiagnostics
            .Concat(outputCompilation.GetDiagnostics())
            .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .ToArray();
        return (PluginGeneratorAssert.NoUnexpectedSourceGeneratorFailures(driver.GetRunResult()), diagnostics);
    }

    private static IEnumerable<MetadataReference> TrustedPlatformReferences()
        => ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES"))?
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(reference => MetadataReference.CreateFromFile(reference)) ?? [];

    private static string UsageSource(string pluginServerInterfaces)
        => $$"""
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using DotBoxD.Abstractions;
            using DotBoxD.Kernels.Sandbox;
            using DotBoxD.Plugins;
            using DotBoxD.Services.Attributes;

            namespace Sample
            {
            [RpcService]
            public interface IAlphaWorld
            {
                [HostBinding("host.alpha.read", "alpha.read", SandboxEffect.Cpu | SandboxEffect.HostStateRead)]
                int Read();
            }

            [RpcService]
            public interface IBetaWorld
            {
                [HostBinding("host.beta.read", "beta.read", SandboxEffect.Cpu | SandboxEffect.HostStateRead)]
                int Read();
            }

            public interface IGameServer : {{pluginServerInterfaces}}
            {
                IGameServer Services { get; }
                DotBoxD.Abstractions.IServerExtensionWireClient WireClient { get; }
                Task<string> EnsureAnonymousKernelAsync(
                    string pluginId,
                    Func<PluginPackage> factory,
                    CancellationToken cancellationToken = default);
            }

            public static class Usage
            {
                public static ValueTask<int> Run(IGameServer server)
                    => server.InvokeAsync(async (IBetaWorld world) =>
                    {
                        return world.Read();
                    });
            }
            }
            """;
}
