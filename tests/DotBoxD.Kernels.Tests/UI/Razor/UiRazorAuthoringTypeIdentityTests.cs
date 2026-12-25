using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using static DotBoxD.Kernels.Tests.UI.Razor.UiRazorFixture;

namespace DotBoxD.Kernels.Tests.UI.Razor;

public sealed class UiRazorAuthoringTypeIdentityTests
{
    [Fact]
    public void An_embedded_internal_copy_does_not_disable_the_genuine_component()
    {
        var embedded = Reference("""
            namespace DotBoxD.UI.Authoring;
            internal sealed class UiRazorComponentAttribute(string path) : System.Attribute;
            internal interface IUiComponent;
            internal sealed class UiBuilder;
            internal sealed class UiElement;
            """);

        var result = GenerateWithReferences("""
            using DotBoxD.UI.Authoring;
            [UiRazorComponent("Counter.ui.razor")]
            public partial class Counter;
            """, "<UiText Text=\"generated\" />", [embedded]);

        Assert.DoesNotContain(result.Output.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        Assert.Contains(result.Result.GeneratedTrees,
            tree => tree.FilePath.EndsWith("Counter.UiRazor.g.cs", StringComparison.Ordinal));
    }

    [Fact]
    public void A_lookalike_local_handler_gets_a_focused_diagnostic()
    {
        var lookalike = Reference("""
            namespace DotBoxD.UI.Authoring;
            public sealed class UiLocalHandlerAttribute : System.Attribute;
            """).WithAliases(["Lookalike"]);

        var result = GenerateWithReferences("""
            extern alias Lookalike;
            using DotBoxD.UI.Authoring;
            [UiRazorComponent("Counter.ui.razor")]
            public partial class Counter
            {
                [Lookalike::DotBoxD.UI.Authoring.UiLocalHandler] public static string Label(int value) => "";
            }
            """, """
            @state int count = 0;
            @kernel label = Ui.Bind(Label, count);
            <UiText Text="@label" />
            """, [lookalike]);

        Assert.Single(result.Diagnostics, diagnostic => diagnostic.Id == "DBXR001");
        Assert.DoesNotContain(result.Output.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
    }

    private static MetadataReference Reference(string source)
    {
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("OtherUi", [CSharpSyntaxTree.ParseText(source)], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var assembly = new MemoryStream();
        Assert.Empty(compilation.Emit(assembly).Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
        return MetadataReference.CreateFromImage(assembly.ToArray());
    }
}
