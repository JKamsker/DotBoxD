using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace DotBoxD.Kernels.Tests.UI.Authoring;

public sealed class UiHandlerLookalikeAttributeSurpriseTests
{
    [Fact]
    public void Source_defined_lookalike_remote_handler_does_not_opt_into_endpoint_generation()
    {
        var result = UiGeneratorFixture.Generate("""
            using System;

            namespace DotBoxD.UI.Authoring
            {
                [AttributeUsage(AttributeTargets.Method)]
                public sealed class UiRemoteHandlerAttribute(int endpointId) : Attribute { }
            }

            public static partial class Handlers
            {
                [DotBoxD.UI.Authoring.UiRemoteHandler(7)]
                public static int Increment(int value) => value + 1;
            }
            """);

        Assert.DoesNotContain(result.Diagnostics, diagnostic => diagnostic.Id == "DBXU001");
        var generated = string.Join("\n", result.Result.GeneratedTrees.Select(tree => tree.ToString()));
        Assert.DoesNotContain("IncrementUiEndpoint", generated, StringComparison.Ordinal);
        Assert.DoesNotContain(result.Output.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void Extern_aliased_lookalike_remote_handler_does_not_opt_into_endpoint_generation()
    {
        var result = UiGeneratorFixture.Generate("""
            extern alias Lookalike;
            using DotBoxD.UI.Authoring;

            public static partial class Handlers
            {
                [Lookalike::DotBoxD.UI.Authoring.UiRemoteHandler(7)]
                public static int Increment(int value) => value + 1;

                [UiRemoteHandler(8)]
                public static string Search(string value) => value;
            }
            """, CreateLookalikeRemoteHandlerReference());

        Assert.Empty(result.Compilation.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
        Assert.DoesNotContain(result.Diagnostics, diagnostic => diagnostic.Id == "DBXU001");
        var generated = string.Join("\n", result.Result.GeneratedTrees.Select(tree => tree.ToString()));
        Assert.DoesNotContain("IncrementUiEndpoint", generated, StringComparison.Ordinal);
        Assert.Contains("SearchUiEndpoint = 8", generated, StringComparison.Ordinal);
        Assert.DoesNotContain(result.Output.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void Genuine_remote_handler_after_lookalike_attribute_still_generates_an_endpoint()
    {
        var result = UiGeneratorFixture.Generate("""
            extern alias Lookalike;
            using DotBoxD.UI.Authoring;

            public static partial class Handlers
            {
                [Lookalike::DotBoxD.UI.Authoring.UiRemoteHandler(7)]
                [UiRemoteHandler(8)]
                public static string Search(string value) => value;
            }
            """, CreateLookalikeRemoteHandlerReference());

        Assert.DoesNotContain(result.Diagnostics, diagnostic => diagnostic.Id == "DBXU001");
        Assert.Contains("SearchUiEndpoint = 8", string.Join("\n", result.Result.GeneratedTrees), StringComparison.Ordinal);
        Assert.DoesNotContain(result.Output.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
    }

    private static MetadataReference CreateLookalikeRemoteHandlerReference()
    {
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("LookalikeUi", [CSharpSyntaxTree.ParseText("""
            using System;

            namespace DotBoxD.UI.Authoring;

            [AttributeUsage(AttributeTargets.Method)]
            public sealed class UiRemoteHandlerAttribute(int endpointId) : Attribute
            {
                public int EndpointId { get; } = endpointId;
            }
            """)], references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var assembly = new MemoryStream();
        var emit = compilation.Emit(assembly);
        Assert.True(emit.Success, string.Join(Environment.NewLine,
            emit.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)));
        return MetadataReference.CreateFromImage(assembly.ToArray()).WithProperties(
            MetadataReferenceProperties.Assembly.WithAliases(["Lookalike"]));
    }
}
