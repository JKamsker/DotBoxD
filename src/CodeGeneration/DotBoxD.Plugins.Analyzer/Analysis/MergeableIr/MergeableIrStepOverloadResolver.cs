using DotBoxD.Plugins.Analyzer.Analysis.InvokeAsync;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace DotBoxD.Plugins.Analyzer.Analysis.MergeableIr;

internal static class MergeableIrStepOverloadResolver
{
    /// <summary>
    /// Lets the compiler bind <c>receiver.Method(step)</c>, the call that the interceptor emits, and returns
    /// the called overload if it is accessible, takes a <c>LoweredPipelineStep</c> and has a compatible result.
    /// </summary>
    public static IMethodSymbol? FindCompatibleOverload(IMethodSymbol original, SemanticModel model)
    {
        var compilation = model.Compilation;
        var typeArguments = original.TypeArguments.Length == 0
            ? string.Empty
            : "<" + string.Join(", ", original.TypeArguments.Select(MergeableIrContractNames.TypeSource)) + ">";
        var call = SyntaxFactory.ParseExpression(
            $"default({MergeableIrContractNames.TypeSource(original.ContainingType)})!.{InvokeAsyncSourceIdentifier.Escape(original.Name)}{typeArguments}" +
            $"(default({MergeableIrContractNames.GlobalLoweredPipelineStep})!)");

        // The interceptor sees neither the caller's private members, so position 0 is outside every type, nor
        // extensions that the caller's file imports, so the receiver type itself must have the overload.
        var overload = model.GetSpeculativeSymbolInfo(0, call, SpeculativeBindingOption.BindAsExpression).Symbol as IMethodSymbol;
        return overload is { MethodKind: MethodKind.Ordinary, IsStatic: false, Parameters.Length: 1 } &&
               compilation.ClassifyCommonConversion(original.ContainingType, overload.ContainingType).IsImplicit &&
               IsLoweredPipelineStep(overload.Parameters[0].Type, compilation) &&
               compilation.IsSymbolAccessibleWithin(overload, compilation.Assembly) &&
               !MergeableIrErrorObsoleteTypeValidator.IsErrorObsolete(overload, compilation) &&
               compilation.ClassifyCommonConversion(overload.ReturnType, original.ReturnType).IsImplicit
            ? overload
            : null;
    }

    private static bool IsLoweredPipelineStep(ITypeSymbol type, Compilation compilation)
        => compilation.GetTypeByMetadataName(MergeableIrContractNames.LoweredPipelineStep) is { } expected &&
           SymbolEqualityComparer.Default.Equals(type, expected);
}
