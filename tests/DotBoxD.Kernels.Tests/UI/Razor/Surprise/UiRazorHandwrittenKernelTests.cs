using Microsoft.CodeAnalysis;
using static DotBoxD.Kernels.Tests.UI.Razor.UiRazorFixture;

namespace DotBoxD.Kernels.Tests.UI.Razor;

public sealed class UiRazorHandwrittenKernelTests
{
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void Handwritten_accessor_supports_disabled_generation_and_overloads(bool disabled, bool overloaded)
    {
        var result = Generate($$"""
            using DotBoxD.UI.Authoring;
            [UiRazorComponent("Counter.ui.razor")]
            public partial class Counter
            {
                [UiLocalHandler(GenerateKernel = {{(!disabled).ToString().ToLowerInvariant()}})]
                public static int Owned(int value) => value;
                {{(overloaded ? "[UiLocalHandler] public static int Owned(int value, int other) => value + other;" : "")}}
                public static UiKernelDefinition<int,int> OwnedUiKernel() => new("manual", "main");
            }
            """, """
            @state int count = 0;
            @kernel update = Ui.Bind(Owned, count);
            <UiButton Text="Update" OnClick="@Ui.Handle(update, count)" />
            """);
        AssertClean(result);
    }

    [Fact]
    public void Nested_handwritten_accessor_resolves_its_containing_types()
    {
        var result = Generate("""
            using DotBoxD.UI.Authoring;
            [UiRazorComponent("Counter.ui.razor")] public partial class Counter { }
            public class Outer
            {
                public class Handlers
                {
                    [UiLocalHandler(GenerateKernel = false)] public static int Label(int value) => value;
                    public static UiKernelDefinition<int,int> LabelUiKernel() => new("manual", "main");
                }
            }
            """, """
            @state int count = 0;
            @kernel update = Ui.Bind(Outer.Handlers.Label, count);
            <UiButton Text="Update" OnClick="@Ui.Handle(update, count)" />
            """);
        AssertClean(result);
    }

    [Theory]
    [InlineData("")]
    [InlineData("public static int OwnedUiKernel() => 0;")]
    public void Disabled_generation_requires_a_compatible_accessor(string accessor)
    {
        var result = Generate($$"""
            using DotBoxD.UI.Authoring;
            [UiRazorComponent("Counter.ui.razor")] public partial class Counter
            {
                [UiLocalHandler(GenerateKernel = false)] public static int Owned(int value) => value;
                {{accessor}}
            }
            """, """
            @state int count = 0;
            @kernel update = Ui.Bind(Owned, count);
            <UiButton Text="Update" OnClick="@Ui.Handle(update, count)" />
            """);
        Assert.Contains(result.Diagnostics, d => d.Id == "DBXR001");
    }

    private static void AssertClean(Authoring.UiGeneratorFixture.Generation result)
    {
        Assert.DoesNotContain(result.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
        Assert.DoesNotContain(result.Output.GetDiagnostics(), d => d.Severity == DiagnosticSeverity.Error);
        Assert.Contains(result.Result.GeneratedTrees, t => t.FilePath.EndsWith("UiRazor.g.cs", StringComparison.Ordinal));
    }
}
