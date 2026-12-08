using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using static DotBoxD.Kernels.Tests.UI.Razor.UiRazorFixture;

namespace DotBoxD.Kernels.Tests.UI.Razor;

public sealed class UiRazorForeignRenderReturnSurpriseTests
{
    [Fact]
    public void Extern_aliased_lookalike_Render_return_reports_a_focused_diagnostic()
    {
        var source = """
            extern alias Lookalike;
            using DotBoxD.UI;
            using DotBoxD.UI.Authoring;

            [UiRazorComponent("Counter.ui.razor")]
            public partial class Counter
            {
                public Lookalike::DotBoxD.UI.Authoring.UiElement Render(UiBuilder builder) => new();
                [UiLocalHandler] public static int Increment(int value) => value + 1;
            }
            """;

        var result = GenerateWithReferences(source, "<UiText Text=\"generated\" />", [CreateForeignUiElementReference()]);

        Assert.Single(result.Diagnostics.Where(diagnostic => diagnostic.Id == "DBXR001"));
        Assert.DoesNotContain(result.Result.GeneratedTrees,
            tree => tree.FilePath.EndsWith("UiRazor.g.cs", StringComparison.Ordinal));
        Assert.DoesNotContain(result.Output.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
    }

    private static MetadataReference CreateForeignUiElementReference()
    {
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("LookalikeUi", [CSharpSyntaxTree.ParseText("""
            namespace DotBoxD.UI.Authoring;

            public sealed class UiElement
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
