using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using static DotBoxD.Kernels.Tests.UI.Razor.UiRazorFixture;

namespace DotBoxD.Kernels.Tests.UI.Razor;

public sealed class UiRazorComponentAttributeIdentitySurpriseTests
{
    [Fact]
    public void Extern_aliased_lookalike_component_attribute_does_not_generate_a_component()
    {
        var source = """
            extern alias Lookalike;

            [Lookalike::DotBoxD.UI.Authoring.UiRazorComponent("ForeignWidget.ui.razor")]
            public partial class ForeignWidget
            {
            }
            """;

        var result = GenerateWithReferences(source, "<UiText Text=\"generated\" />", [CreateForeignAttributeReference()],
            "/authoring/ForeignWidget.ui.razor");

        Assert.DoesNotContain(result.Diagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        Assert.DoesNotContain(result.Diagnostics, diagnostic => diagnostic.Id == "DBXR001");
        Assert.DoesNotContain(result.Result.GeneratedTrees,
            tree => tree.FilePath.EndsWith("ForeignWidget.UiRazor.g.cs", StringComparison.Ordinal));
    }

    [Fact]
    public void Genuine_component_attribute_still_generates_a_component()
    {
        var source = """
            using DotBoxD.UI.Authoring;

            [UiRazorComponent("GenuineWidget.ui.razor")]
            public partial class GenuineWidget
            {
            }
            """;

        var result = Generate(source, "<UiText Text=\"generated\" />", "/authoring/GenuineWidget.ui.razor");

        Assert.DoesNotContain(result.Diagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        Assert.DoesNotContain(result.Diagnostics, diagnostic => diagnostic.Id == "DBXR001");
        Assert.Contains(result.Result.GeneratedTrees,
            tree => tree.FilePath.EndsWith("GenuineWidget.UiRazor.g.cs", StringComparison.Ordinal));
    }

    private static MetadataReference CreateForeignAttributeReference()
    {
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("LookalikeUi", [CSharpSyntaxTree.ParseText("""
            namespace DotBoxD.UI.Authoring;

            [System.AttributeUsage(System.AttributeTargets.Class)]
            public sealed class UiRazorComponentAttribute(string path) : System.Attribute
            {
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
