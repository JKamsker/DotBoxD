using System.Collections.Immutable;
using DotBoxD.Plugins;
using DotBoxD.Plugins.Analyzer.Analysis;
using DotBoxD.Services.Attributes;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace DotBoxD.Kernels.Tests.PluginAnalyzer.Generated;

public sealed class InvokeAsyncForeignPluginServerIdentitySurpriseTests
{
    [Fact]
    public void Foreign_IPluginServer_interface_does_not_select_its_world_for_InvokeAsync()
    {
        var (result, diagnostics) = RunGenerator(Source, CompileForeignPluginServerInterface());
        var generatedSource = string.Join("\n", result.GeneratedTrees.Select(tree => tree.ToString()));

        Assert.DoesNotContain(diagnostics, diagnostic => diagnostic.Id == "CS9144");
        Assert.DoesNotContain(diagnostics, diagnostic => diagnostic.Id == "DBXK100");
        Assert.DoesNotContain("IPluginServer<global::Sample.IForeignWorld>", generatedSource, StringComparison.Ordinal);
        Assert.Contains("IPluginServer<global::Sample.IGameWorld>", generatedSource, StringComparison.Ordinal);
        Assert.Contains("AnonymousInvokeAsync", generatedSource, StringComparison.Ordinal);
    }

    private static (GeneratorDriverRunResult Result, IReadOnlyList<Diagnostic> Diagnostics) RunGenerator(
        string source,
        MetadataReference foreignReference)
    {
        var parseOptions = CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Preview).WithFeatures(
            [new KeyValuePair<string, string>("InterceptorsNamespaces", "DotBoxD.Plugins.Generated")]);
        var compilation = CSharpCompilation.Create(
            "InvokeAsyncForeignPluginServerIdentity",
            [CSharpSyntaxTree.ParseText(source, parseOptions)],
            TrustedPlatformReferences()
                .Append(foreignReference)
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

    private static MetadataReference CompileForeignPluginServerInterface()
    {
        var compilation = CSharpCompilation.Create(
            "ForeignPluginServerInterface",
            [CSharpSyntaxTree.ParseText("""
                namespace DotBoxD.Abstractions
                {
                    public interface IPluginServer<TWorld> where TWorld : class;
                }
                """, CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Preview))],
            TrustedPlatformReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        using var stream = new MemoryStream();
        var emit = compilation.Emit(stream);
        Assert.True(emit.Success, string.Join(Environment.NewLine, emit.Diagnostics));
        return MetadataReference.CreateFromImage(stream.ToArray())
            .WithAliases(ImmutableArray.Create("Foreign"));
    }

    private static IEnumerable<MetadataReference> TrustedPlatformReferences()
        => ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES"))?
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(reference => MetadataReference.CreateFromFile(reference)) ?? [];

    private const string Source = """
        extern alias Foreign;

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
        public interface IGameWorld
        {
            [HostBinding("host.world.read", "world.read", SandboxEffect.Cpu | SandboxEffect.HostStateRead)]
            int Read();
        }

        public interface IForeignWorld;

        public interface IGameServer : Foreign::DotBoxD.Abstractions.IPluginServer<IForeignWorld>, IPluginServer<IGameWorld>
        {
            IGameServer Services { get; }
            DotBoxD.Abstractions.IServerExtensionWireClient WireClient { get; }
            Task<string> EnsureAnonymousKernelAsync(string pluginId, Func<PluginPackage> factory, CancellationToken cancellationToken = default);
        }

        public static class Usage
        {
            public static ValueTask<int> Run(IGameServer server)
                => server.InvokeAsync(async (IGameWorld world) =>
                {
                    return world.Read();
                });
        }
        }
        """;
}
