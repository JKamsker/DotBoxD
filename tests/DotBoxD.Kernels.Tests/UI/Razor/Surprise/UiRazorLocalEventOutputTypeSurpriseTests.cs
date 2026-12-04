using Microsoft.CodeAnalysis;
using static DotBoxD.Kernels.Tests.UI.Razor.UiRazorFixture;

namespace DotBoxD.Kernels.Tests.UI.Razor;

public sealed class UiRazorLocalEventOutputTypeSurpriseTests
{
    private const string Component = """
        using DotBoxD.UI.Authoring;
        [UiRazorComponent("Counter.ui.razor")]
        public partial class Counter
        {
            [UiLocalHandler] public static string Label() => "updated";
        }
        """;

    [Fact]
    public void Local_event_output_state_type_mismatch_reports_a_markup_diagnostic_before_generated_code_compiles()
    {
        var result = Generate(Component, """
            @state bool shown = false;
            @kernel label = Ui.Bind(Label);
            <UiButton Text="Update" OnClick="@Ui.Handle(label, shown)" />
            """);

        Assert.Single(result.Diagnostics.Where(diagnostic => diagnostic.Id == "DBXR001"));
        Assert.DoesNotContain(result.Result.GeneratedTrees,
            tree => tree.FilePath.EndsWith("UiRazor.g.cs", StringComparison.Ordinal));
        Assert.DoesNotContain(result.Output.GetDiagnostics(),
            diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void Local_event_with_matching_output_state_type_is_accepted()
    {
        var result = Generate(Component, """
            @state string label = "initial";
            @kernel update = Ui.Bind(Label);
            <UiButton Text="Update" OnClick="@Ui.Handle(update, label)" />
        """);

        Assert.DoesNotContain(result.Diagnostics, diagnostic => diagnostic.Id == "DBXR001");
        Assert.Contains(result.Result.GeneratedTrees,
            tree => tree.FilePath.EndsWith("UiRazor.g.cs", StringComparison.Ordinal));
        Assert.DoesNotContain(result.Output.GetDiagnostics(),
            diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void Qualified_local_event_uses_the_qualified_handler_output_type()
    {
        var result = Generate("""
            using DotBoxD.UI.Authoring;
            [UiRazorComponent("Counter.ui.razor")]
            public partial class Counter
            {
                [UiLocalHandler] public static bool Label() => true;
            }
            public partial class Other
            {
                [UiLocalHandler] public static string Label() => "updated";
            }
            """, """
            @state string label = "initial";
            @kernel update = Ui.Bind(Other.Label);
            <UiButton Text="Update" OnClick="@Ui.Handle(update, label)" />
            """);

        Assert.DoesNotContain(result.Diagnostics, diagnostic => diagnostic.Id == "DBXR001");
        Assert.Contains(result.Result.GeneratedTrees,
            tree => tree.FilePath.EndsWith("UiRazor.g.cs", StringComparison.Ordinal));
        Assert.DoesNotContain(result.Output.GetDiagnostics(),
            diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void Unresolved_qualified_local_handler_reports_a_markup_diagnostic()
    {
        var result = Generate("""
            using DotBoxD.UI.Authoring;
            [UiRazorComponent("Counter.ui.razor")]
            public partial class Counter { }
            public partial class Other { }
            """, """
            @state string label = "initial";
            @kernel update = Ui.Bind(Other.Label);
            <UiButton Text="Update" OnClick="@Ui.Handle(update, label)" />
            """);

        Assert.Single(result.Diagnostics.Where(diagnostic => diagnostic.Id == "DBXR001"));
        Assert.DoesNotContain(result.Result.GeneratedTrees,
            tree => tree.FilePath.EndsWith("UiRazor.g.cs", StringComparison.Ordinal));
        Assert.DoesNotContain(result.Output.GetDiagnostics(),
            diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
    }
}
