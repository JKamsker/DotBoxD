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
    public static IMethodSymbol? FindCompatibleOverload(
        IMethodSymbol original,
        INamedTypeSymbol receiverType,
        SemanticModel model)
    {
        var compilation = model.Compilation;
        if (receiverType.TypeArguments.Any(static argument => argument is ITypeParameterSymbol))
        {
            var direct = FindGenericReceiverOverload(original, compilation);
            if (direct is not null)
            {
                return direct;
            }
        }

        var typeArguments = original.TypeArguments.Length == 0
            ? string.Empty
            : "<" + string.Join(", ", original.TypeArguments.Select(LookupTypeSource)) + ">";
        var call = SyntaxFactory.ParseExpression(
            $"default({LookupTypeSource(receiverType)})!.{InvokeAsyncSourceIdentifier.Escape(original.Name)}{typeArguments}" +
            $"(default({MergeableIrContractNames.GlobalLoweredPipelineStep})!)");

        // The interceptor sees neither the caller's private members, so position 0 is outside every type, nor
        // extensions that the caller's file imports, so the receiver type itself must have the overload.
        var overload = model.GetSpeculativeSymbolInfo(0, call, SpeculativeBindingOption.BindAsExpression).Symbol as IMethodSymbol;
        if (receiverType.TypeArguments.Any(static argument => argument is ITypeParameterSymbol) &&
            (overload is null || overload.Parameters.Length != 1 || !IsLoweredPipelineStep(overload.Parameters[0].Type, compilation)))
        {
            overload = FindGenericReceiverOverload(original, compilation);
        }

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

    private static IMethodSymbol? FindGenericReceiverOverload(IMethodSymbol original, Compilation compilation)
    {
        var candidates = new List<IMethodSymbol>();
        for (var type = original.ContainingType; type is not null; type = type.BaseType)
        {
            candidates.AddRange(type.GetMembers(original.Name).OfType<IMethodSymbol>());
        }

        foreach (var @interface in original.ContainingType.AllInterfaces)
        {
            candidates.AddRange(@interface.GetMembers(original.Name).OfType<IMethodSymbol>());
        }

        var matches = candidates.Where(candidate =>
                candidate.MethodKind == MethodKind.Ordinary &&
                !candidate.IsStatic &&
                candidate.Parameters.Length == 1 &&
                IsLoweredPipelineStep(candidate.Parameters[0].Type, compilation) &&
                compilation.IsSymbolAccessibleWithin(candidate, compilation.Assembly) &&
                !MergeableIrErrorObsoleteTypeValidator.IsErrorObsolete(candidate, compilation) &&
                compilation.ClassifyCommonConversion(candidate.ReturnType, original.ReturnType).IsImplicit)
            .ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }

    private static string LookupTypeSource(ITypeSymbol type)
    {
        if (type is ITypeParameterSymbol)
        {
            return "object";
        }

        if (type is not INamedTypeSymbol { IsGenericType: true } named)
        {
            return MergeableIrContractNames.TypeSource(type);
        }

        var prefix = named.ContainingType is { } containing
            ? LookupTypeSource(containing) + "."
            : named.ContainingNamespace.IsGlobalNamespace ? string.Empty : named.ContainingNamespace.ToDisplayString() + ".";
        return (named.ContainingType is null ? MergeableIrGenerationPrefix : string.Empty) + prefix + named.Name + "<" +
            string.Join(", ", named.TypeArguments.Select(LookupTypeSource)) + ">";
    }

    private const string MergeableIrGenerationPrefix = "global::";
}
