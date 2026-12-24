using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace DotBoxD.Plugins.Analyzer.Analysis.MergeableIr;

internal static class MergeableIrStepOverloadResolver
{
    public static bool HasCompatibleOverload(
        INamedTypeSymbol receiverType,
        IMethodSymbol original,
        Compilation compilation)
    {
        IMethodSymbol? match = null;
        foreach (var current in ReceiverAndInheritedInterfaces(receiverType))
        {
            foreach (var member in current.GetMembers(original.Name).OfType<IMethodSymbol>())
            {
                if (!IsCompatibleStepOverload(member, original, compilation))
                {
                    continue;
                }

                if (match is not null && !SymbolEqualityComparer.Default.Equals(match, member))
                {
                    return false;
                }

                match = member;
            }
        }

        return match is not null;
    }

    private static bool IsCompatibleStepOverload(
        IMethodSymbol candidate,
        IMethodSymbol original,
        Compilation compilation)
        => !SymbolEqualityComparer.Default.Equals(candidate, original) &&
           candidate.MethodKind == MethodKind.Ordinary &&
           !candidate.IsStatic &&
           candidate.TypeParameters.Length == original.TypeParameters.Length &&
           candidate.Parameters.Length == 1 &&
           candidate.Parameters[0].RefKind == RefKind.None &&
           IsLoweredPipelineStep(candidate.Parameters[0].Type, compilation) &&
           compilation is CSharpCompilation csharpCompilation &&
           csharpCompilation.ClassifyConversion(candidate.ReturnType, original.ReturnType).IsImplicit;

    private static IEnumerable<INamedTypeSymbol> ReceiverAndInheritedInterfaces(INamedTypeSymbol receiverType)
    {
        for (INamedTypeSymbol? current = receiverType; current is not null; current = current.BaseType)
        {
            yield return current;
        }

        if (receiverType.TypeKind == TypeKind.Interface)
        {
            foreach (var @interface in receiverType.AllInterfaces)
            {
                yield return @interface;
            }
        }
    }

    private static bool IsLoweredPipelineStep(ITypeSymbol type, Compilation compilation)
        => compilation.GetTypeByMetadataName(MergeableIrContractNames.LoweredPipelineStep) is { } expected &&
           SymbolEqualityComparer.Default.Equals(type, expected);
}
