using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace DotBoxD.Plugins.Analyzer.Analysis.MergeableIr;

internal static class MergeableIrStepOverloadResolver
{
    /// <summary>
    /// Lets the compiler bind <c>receiver.Method(step)</c>, the call that the interceptor emits, and checks
    /// that it finds an accessible overload for <c>LoweredPipelineStep</c> with a compatible result.
    /// </summary>
    public static bool HasCompatibleOverload(
        InvocationExpressionSyntax invocation,
        IMethodSymbol original,
        SemanticModel model)
    {
        var compilation = model.Compilation;
        var typeArguments = original.TypeArguments.Length == 0 ? "" : "<" + string.Join(", ", original.TypeArguments.Select(Name)) + ">";
        var call = SyntaxFactory.ParseExpression(
            $"default({Name(original.ContainingType)})!.{original.Name}{typeArguments}" +
            $"(default({MergeableIrContractNames.GlobalLoweredPipelineStep})!)");
        return model.GetSpeculativeSymbolInfo(
                   invocation.SpanStart, call, SpeculativeBindingOption.BindAsExpression).Symbol is IMethodSymbol
        {
            MethodKind: MethodKind.Ordinary, IsStatic: false, Parameters: { Length: 1 } parameters
        } overload &&
               IsLoweredPipelineStep(parameters[0].Type, compilation) &&
               compilation.IsSymbolAccessibleWithin(overload, compilation.Assembly) &&
               !MergeableIrErrorObsoleteTypeValidator.IsErrorObsolete(overload, compilation) &&
               compilation.ClassifyCommonConversion(overload.ReturnType, original.ReturnType).IsImplicit;
    }

    private static string Name(ITypeSymbol type) => type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

    private static bool IsLoweredPipelineStep(ITypeSymbol type, Compilation compilation)
        => compilation.GetTypeByMetadataName(MergeableIrContractNames.LoweredPipelineStep) is { } expected &&
           SymbolEqualityComparer.Default.Equals(type, expected);
}
