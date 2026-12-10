using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using static DotBoxD.Kernels.Tests.UI.Razor.UiRazorFixture;

namespace DotBoxD.Kernels.Tests.UI.Razor;

public sealed class UiRazorCompositionSurpriseTests
{
    private const string Component = """
        using DotBoxD.UI.Authoring;
        [UiRazorComponent("Counter.ui.razor")]
        public partial class Counter;
        """;

    [Fact]
    public void Unknown_composition_type_reports_a_markup_diagnostic_before_generated_code_compiles()
    {
        var result = Generate(Component, """<UiComponent Type="MissingComponent" />""");

        var diagnostic = Assert.Single(result.Diagnostics.Where(diagnostic => diagnostic.Id == "DBXR001"));
        Assert.Contains("MissingComponent", diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.Equal("Counter.ui.razor", Path.GetFileName(diagnostic.Location.GetLineSpan().Path));
        Assert.DoesNotContain(result.Result.GeneratedTrees,
            tree => tree.FilePath.EndsWith("UiRazor.g.cs", StringComparison.Ordinal));
        Assert.DoesNotContain(result.Output.GetDiagnostics(),
            diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void Attributed_partial_components_are_available_before_their_interfaces_are_generated()
    {
        const string source = """
            using DotBoxD.UI.Authoring;
            [UiRazorComponent("Counter.ui.razor")]
            public partial class Counter;
            [UiRazorComponent("Child.ui.razor")]
            public partial class Child;
            """;

        var result = Generate(source, """<UiComponent Type="Child" />""", extraFiles: ("/authoring/Child.ui.razor", "<UiText />"));

        Assert.DoesNotContain(result.Diagnostics, diagnostic => diagnostic.Id == "DBXR001");
        Assert.DoesNotContain(result.Output.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void Attributed_components_with_handwritten_Render_are_not_treated_as_generator_backed()
    {
        const string source = """
            using DotBoxD.UI.Authoring;
            [UiRazorComponent("Counter.ui.razor")]
            public partial class Counter;
            [UiRazorComponent("Counter.ui.razor")]
            public partial class Child
            {
                public UiElement Render(UiBuilder builder) => builder.Text("child");
            }
            """;

        var result = Generate(source, """<UiComponent Type="Child" />""");

        Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Id == "DBXR001");
        Assert.DoesNotContain(result.Output.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void Self_composition_reports_a_markup_diagnostic_instead_of_recursing_forever()
    {
        var result = Generate(Component, """<UiComponent Type="Counter" />""");

        var diagnostic = Assert.Single(result.Diagnostics.Where(diagnostic => diagnostic.Id == "DBXR001"));
        Assert.Contains("Counter", diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.DoesNotContain(result.Result.GeneratedTrees,
            tree => tree.FilePath.EndsWith("UiRazor.g.cs", StringComparison.Ordinal));
        Assert.DoesNotContain(result.Output.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void Abstract_generator_backed_compositions_report_a_markup_diagnostic()
    {
        const string source = """
            using DotBoxD.UI.Authoring;
            [UiRazorComponent("Counter.ui.razor")]
            public partial class Counter;
            [UiRazorComponent("Child.ui.razor")]
            public abstract partial class Child;
            """;

        var result = Generate(source, """<UiComponent Type="Child" />""", extraFiles: ("/authoring/Child.ui.razor", "<UiText />"));

        Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Id == "DBXR001" &&
            diagnostic.GetMessage().Contains("concrete", StringComparison.Ordinal));
        Assert.DoesNotContain(result.Output.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void Lookalike_IUiComponent_interfaces_report_a_markup_diagnostic_before_generated_code_compiles()
    {
        var foreignInterface = ForeignIUiComponentReference();
        const string source = """
            extern alias ForeignUi;
            using DotBoxD.UI.Authoring;
            [UiRazorComponent("Counter.ui.razor")]
            public partial class Counter;
            public sealed class ForeignWidget : ForeignUi::DotBoxD.UI.Authoring.IUiComponent;
            """;

        var result = GenerateWithAdditionalReference(source, """<UiComponent Type="ForeignWidget" />""", foreignInterface);

        Assert.Single(result.Diagnostics.Where(diagnostic => diagnostic.Id == "DBXR001"));
        Assert.DoesNotContain(result.Result.GeneratedTrees,
            tree => tree.FilePath.EndsWith("UiRazor.g.cs", StringComparison.Ordinal));
        Assert.DoesNotContain(result.Output.GetDiagnostics(),
            diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
    }

    [Theory]
    [InlineData("Child")]
    [InlineData("Outer.Child")]
    public void Concrete_interface_compositions_resolve_as_the_generated_C_sharp_will(string type)
    {
        const string source = """
            using DotBoxD.UI.Authoring;
            [UiRazorComponent("Counter.ui.razor")]
            public partial class Counter;
            public struct Child : IUiComponent
            {
                public UiElement Render(UiBuilder builder) => builder.Text("child");
            }
            public static class Outer
            {
                public sealed class Child : IUiComponent
                {
                    public UiElement Render(UiBuilder builder) => builder.Text("child");
                }
            }
            """;

        var result = Generate(source, "<UiComponent Type=\"" + type + "\" />");

        Assert.DoesNotContain(result.Diagnostics, diagnostic => diagnostic.Id == "DBXR001");
        Assert.DoesNotContain(result.Output.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
    }

    private static MetadataReference ForeignIUiComponentReference()
    {
        const string source = """
            namespace DotBoxD.UI.Authoring;

            public interface IUiComponent;
            """;
        var paths = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator);
        var compilation = CSharpCompilation.Create(
            "ForeignUiComponent",
            [CSharpSyntaxTree.ParseText(source)],
            paths.Select(path => MetadataReference.CreateFromFile(path)),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var stream = new MemoryStream();
        var emit = compilation.Emit(stream);
        Assert.True(emit.Success, string.Join(Environment.NewLine, emit.Diagnostics));
        return MetadataReference.CreateFromImage(stream.ToArray()).WithProperties(
            MetadataReferenceProperties.Assembly.WithAliases(ImmutableArray.Create("ForeignUi")));
    }
}
