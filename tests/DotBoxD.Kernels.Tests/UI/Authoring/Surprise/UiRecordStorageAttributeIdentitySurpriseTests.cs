using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using static DotBoxD.Kernels.Tests.UI.Authoring.UiGeneratorFixture;

namespace DotBoxD.Kernels.Tests.UI.Authoring;

public sealed class UiRecordStorageAttributeIdentitySurpriseTests
{
    [Fact]
    public void Lookalike_explicit_layout_attribute_does_not_reject_local_dto()
    {
        var result = Generate(
            """
            extern alias ForeignStructLayout;
            using DotBoxD.UI.Authoring;

            [ForeignStructLayout.System.Runtime.InteropServices.StructLayout(
                ForeignStructLayout.System.Runtime.InteropServices.LayoutKind.Explicit)]
            public struct Box
            {
                [ForeignStructLayout.System.Runtime.InteropServices.FieldOffset(0)]
                public int Value;
                public Box(int value) => Value = value;
            }

            public static partial class Counter
            {
                [UiLocalHandler] public static int Make(int value) => new Box(value).Value;
            }
            """,
            ForeignStructLayoutReference());

        Assert.Empty(result.Compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error));
        Assert.DoesNotContain(result.Diagnostics, d => d.Id == "DBXU001");
        Assert.Contains(result.Result.GeneratedTrees, tree => tree.ToString().Contains("MakeUiKernel", StringComparison.Ordinal));
    }

    [Fact]
    public void Framework_explicit_layout_attribute_rejects_local_dto()
    {
        var result = Generate(
            """
            using DotBoxD.UI.Authoring;
            using System.Runtime.InteropServices;

            [StructLayout(LayoutKind.Explicit)]
            public struct Box
            {
                [FieldOffset(0)]
                public int Value;
                public Box(int value) => Value = value;
            }

            public static partial class Counter
            {
                [UiLocalHandler] public static int Make(int value) => new Box(value).Value;
            }
            """);

        Assert.Empty(result.Compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error));
        Assert.Contains(result.Diagnostics, d => d.Id == "DBXU001");
        Assert.Empty(result.Result.GeneratedTrees);
    }

    [Fact]
    public void Framework_sequential_layout_attribute_allows_local_dto()
    {
        var result = Generate(
            """
            using DotBoxD.UI.Authoring;
            using System.Runtime.InteropServices;

            [StructLayout(LayoutKind.Sequential)]
            public struct Box
            {
                public int Value;
                public Box(int value) => Value = value;
            }

            public static partial class Counter
            {
                [UiLocalHandler] public static int Make(int value) => new Box(value).Value;
            }
            """);

        Assert.Empty(result.Compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error));
        Assert.DoesNotContain(result.Diagnostics, d => d.Id == "DBXU001");
        Assert.Contains(result.Result.GeneratedTrees, tree => tree.ToString().Contains("MakeUiKernel", StringComparison.Ordinal));
    }

    private static MetadataReference ForeignStructLayoutReference()
    {
        var paths = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator);
        var references = paths.Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create(
            "ForeignStructLayout",
            [CSharpSyntaxTree.ParseText(
                """
                namespace System.Runtime.InteropServices
                {
                    public enum LayoutKind { Sequential = 0, Explicit = 2 }

                    [System.AttributeUsage(System.AttributeTargets.Field)]
                    public sealed class FieldOffsetAttribute : System.Attribute
                    {
                        public FieldOffsetAttribute(int offset) { }
                    }

                    [System.AttributeUsage(System.AttributeTargets.Struct)]
                    public sealed class StructLayoutAttribute : System.Attribute
                    {
                        public StructLayoutAttribute(LayoutKind kind) { }
                    }
                }
                """)],
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        using var stream = new MemoryStream();
        var emitted = compilation.Emit(stream);
        Assert.True(emitted.Success, string.Join("\n", emitted.Diagnostics));
        return MetadataReference.CreateFromImage(stream.ToArray()).WithAliases(
            ImmutableArray.Create("ForeignStructLayout"));
    }
}
