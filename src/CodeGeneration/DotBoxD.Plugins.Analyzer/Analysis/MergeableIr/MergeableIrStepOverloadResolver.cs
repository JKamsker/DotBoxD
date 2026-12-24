using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace DotBoxD.Plugins.Analyzer.Analysis.MergeableIr;

internal static class MergeableIrStepOverloadResolver
{
    /// <summary>
    /// Finds out whether <c>receiver.Method(step)</c>, which the interceptor emits, binds to exactly one
    /// overload with a compatible result. As in C#, a member hides the overloads that it overrides or redeclares.
    /// </summary>
    public static bool HasCompatibleOverload(
        INamedTypeSymbol receiverType,
        IMethodSymbol original,
        Compilation compilation)
    {
        var overloads = receiverType.TypeKind == TypeKind.Interface
            ? VisibleInterfaceOverloads(receiverType, original, compilation)
            : MostDerivedClassOverloads(receiverType, original, compilation);
        return overloads.Length == 1 &&
               !MergeableIrErrorObsoleteTypeValidator.IsErrorObsolete(overloads[0], compilation) &&
               HasCompatibleReturnType(overloads[0], original, compilation);
    }

    private static IMethodSymbol[] MostDerivedClassOverloads(
        INamedTypeSymbol receiverType,
        IMethodSymbol original,
        Compilation compilation)
    {
        for (var current = receiverType; current is not null; current = current.BaseType)
        {
            var overloads = StepOverloads(current, original, compilation).ToArray();
            if (overloads.Length > 0)
            {
                return overloads;
            }
        }

        return [];
    }

    private static IMethodSymbol[] VisibleInterfaceOverloads(
        INamedTypeSymbol receiverType,
        IMethodSymbol original,
        Compilation compilation)
    {
        var overloads = receiverType.AllInterfaces.Insert(0, receiverType)
            .SelectMany(type => StepOverloads(type, original, compilation))
            .ToArray();
        return overloads.Where(overload => !overloads.Any(other => IsHiddenBy(overload, other))).ToArray();
    }

    private static bool IsHiddenBy(IMethodSymbol overload, IMethodSymbol other)
        => other.ContainingType.AllInterfaces.Any(
            type => SymbolEqualityComparer.Default.Equals(type, overload.ContainingType));

    private static IEnumerable<IMethodSymbol> StepOverloads(
        INamedTypeSymbol type,
        IMethodSymbol original,
        Compilation compilation)
        => type.GetMembers(original.Name).OfType<IMethodSymbol>()
            .Where(candidate => IsStepOverload(candidate, original, compilation));

    private static bool IsStepOverload(
        IMethodSymbol candidate,
        IMethodSymbol original,
        Compilation compilation)
        => candidate.MethodKind == MethodKind.Ordinary &&
           compilation.IsSymbolAccessibleWithin(candidate, compilation.Assembly) &&
           !candidate.IsStatic &&
           candidate.TypeParameters.Length == original.TypeParameters.Length &&
           candidate.Parameters.Length == 1 &&
           candidate.Parameters[0].RefKind == RefKind.None &&
           IsLoweredPipelineStep(candidate.Parameters[0].Type, compilation);

    private static bool HasCompatibleReturnType(
        IMethodSymbol overload,
        IMethodSymbol original,
        Compilation compilation)
    {
        // The original carries the call's type arguments, so the overload needs them as well.
        var called = original.IsGenericMethod ? overload.Construct(original.TypeArguments.ToArray()) : overload;
        return compilation is CSharpCompilation csharpCompilation &&
               csharpCompilation.ClassifyConversion(called.ReturnType, original.ReturnType).IsImplicit;
    }

    private static bool IsLoweredPipelineStep(ITypeSymbol type, Compilation compilation)
        => compilation.GetTypeByMetadataName(MergeableIrContractNames.LoweredPipelineStep) is { } expected &&
           SymbolEqualityComparer.Default.Equals(type, expected);
}
