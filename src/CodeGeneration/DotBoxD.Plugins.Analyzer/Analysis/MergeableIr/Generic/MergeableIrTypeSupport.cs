using DotBoxD.Plugins.Analyzer.Analysis.Lowering;
using DotBoxD.Plugins.Analyzer.Analysis.Rpc;
using Microsoft.CodeAnalysis;

namespace DotBoxD.Plugins.Analyzer.Analysis.MergeableIr;

internal static class MergeableIrTypeSupport
{
    public static void EnsureNameableTypes(MergeableIrMarkedLoweringCall call, GenericTypeContext typeContext)
    {
        if (call.Method.ContainingType.IsValueType)
        {
            throw new NotSupportedException("a struct receiver cannot be intercepted; use a class or interface pipeline.");
        }

        ITypeSymbol[] named =
            [call.InputType, call.OutputType, call.Method.ContainingType, call.Method.ReturnType, .. call.Method.TypeArguments];
        foreach (var type in named)
        {
            if (ContainsTypeParameter(type, typeContext.Map))
            {
                throw new NotSupportedException(
                    $"type '{type.ToDisplayString()}' uses a type parameter of the caller; generated mergeable IR source cannot name it.");
            }

            RpcGeneratedClientAccessibility.EnsureAccessible(type, $"type '{type.ToDisplayString()}'");
        }
    }

    public static string? GenericSandboxTypeSource(ITypeSymbol type, IReadOnlyDictionary<ISymbol, string> substitution)
        => substitution.TryGetValue(type, out var parameterName) &&
           type is ITypeParameterSymbol &&
           parameterName.IndexOf('.') < 0 &&
           parameterName.IndexOf('?') < 0
            ? $"{DotBoxDGenerationNames.TypeNames.GlobalSandboxType}.Scalar(typeof({parameterName}).FullName ?? typeof({parameterName}).Name)"
            : null;

    public static string RewriteType(ITypeSymbol type, IReadOnlyDictionary<ISymbol, string> substitution)
    {
        if (substitution.TryGetValue(type, out var parameterName))
        {
            return parameterName;
        }

        if (type is not INamedTypeSymbol { IsGenericType: true } named)
        {
            return MergeableIrContractNames.TypeSource(type);
        }

        var source = MergeableIrContractNames.TypeSource(named);
        foreach (var argument in named.TypeArguments)
        {
            source = source.Replace(
                MergeableIrContractNames.TypeSource(argument),
                RewriteType(argument, substitution));
        }

        return source;
    }

    private static bool ContainsTypeParameter(ITypeSymbol? type, IReadOnlyDictionary<ISymbol, string> substitution)
        => type switch
        {
            ITypeParameterSymbol parameter => !substitution.ContainsKey(parameter),
            IArrayTypeSymbol array => ContainsTypeParameter(array.ElementType, substitution),
            INamedTypeSymbol named => named.TypeArguments.Any(argument => ContainsTypeParameter(argument, substitution)) ||
                                      ContainsTypeParameter(named.ContainingType, substitution),
            _ => false
        };

    internal sealed record GenericTypeContext(
        IReadOnlyDictionary<ISymbol, string> Map,
        string? TypeParameters,
        string TypeArguments)
    {
        public static GenericTypeContext Create(INamedTypeSymbol receiverType)
        {
            var map = new Dictionary<ISymbol, string>(SymbolEqualityComparer.Default);
            var parameters = new List<string>();
            for (var i = 0; i < receiverType.TypeArguments.Length && i < receiverType.ConstructedFrom.TypeParameters.Length; i++)
            {
                var parameter = receiverType.ConstructedFrom.TypeParameters[i];
                var argument = receiverType.TypeArguments[i];
                var replacement = argument is ITypeParameterSymbol typeParameter
                    ? typeParameter.Name
                    : MergeableIrContractNames.TypeSource(argument);
                if (!map.ContainsKey(parameter))
                {
                    map.Add(parameter, replacement);
                    if (argument is ITypeParameterSymbol)
                    {
                        parameters.Add(replacement);
                    }
                }
            }

            var typeParameters = parameters.Count == 0 ? null : string.Join(", ", parameters);
            return new GenericTypeContext(
                map,
                typeParameters,
                parameters.Count == 0 ? string.Empty : "<" + typeParameters + ">");
        }
    }
}
