using DotBoxD.Plugins.Analyzer.Analysis.Lowering;
using DotBoxD.Plugins.Analyzer.Analysis.Rpc;
using DotBoxD.Plugins.Analyzer.Analysis.PluginServer;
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
            return parameterName + (type.NullableAnnotation == NullableAnnotation.Annotated && type is ITypeParameterSymbol ? "?" : string.Empty);
        }

        if (type is IArrayTypeSymbol array)
        {
            return RewriteType(array.ElementType, substitution) + "[]";
        }

        if (type is not INamedTypeSymbol { IsGenericType: true } named)
        {
            return MergeableIrContractNames.TypeSource(type);
        }

        var prefix = named.ContainingType is { } containing
            ? RewriteType(containing, substitution) + "."
            : named.ContainingNamespace.IsGlobalNamespace ? string.Empty : named.ContainingNamespace.ToDisplayString() + ".";
        return (named.ContainingType is null ? DotBoxDGenerationNames.TypeNames.GlobalPrefix : string.Empty) + prefix + named.Name + "<" +
            string.Join(", ", named.TypeArguments.Select(argument => RewriteType(argument, substitution))) + ">";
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
        string TypeArguments,
        string? TypeParameterConstraints)
    {
        public static GenericTypeContext Create(INamedTypeSymbol receiverType)
        {
            var map = new Dictionary<ISymbol, string>(SymbolEqualityComparer.Default);
            var parameters = new List<string>();
            var constraints = new List<string>();
            var usedNames = new HashSet<string>(StringComparer.Ordinal) { "Span", "receiver", "lowered" };
            for (var i = 0; i < receiverType.TypeArguments.Length && i < receiverType.ConstructedFrom.TypeParameters.Length; i++)
            {
                var parameter = receiverType.ConstructedFrom.TypeParameters[i];
                var argument = receiverType.TypeArguments[i];
                foreach (var freeParameter in FreeParameters(argument))
                {
                    if (map.ContainsKey(freeParameter))
                        continue;
                    var generatedName = AllocateName(freeParameter.Name, usedNames);
                    map.Add(freeParameter, generatedName);
                    parameters.Add(generatedName);
                    var clause = ConstraintClause(generatedName, freeParameter);
                    if (clause.Length > 0)
                        constraints.Add(clause);
                }

                var replacement = argument is ITypeParameterSymbol typeParameter && map.TryGetValue(typeParameter, out var replacementName)
                    ? replacementName
                    : RewriteType(argument, map);
                if (!map.ContainsKey(parameter))
                    map.Add(parameter, replacement);
            }

            var typeParameters = parameters.Count == 0 ? null : string.Join(", ", parameters);
            return new GenericTypeContext(
                map,
                typeParameters,
                parameters.Count == 0 ? string.Empty : "<" + typeParameters + ">",
                constraints.Count == 0 ? null : string.Join(" ", constraints));
        }

        private static IEnumerable<ITypeParameterSymbol> FreeParameters(ITypeSymbol type)
            => type switch
            {
                ITypeParameterSymbol parameter => [parameter],
                IArrayTypeSymbol array => FreeParameters(array.ElementType),
                INamedTypeSymbol named => named.TypeArguments.SelectMany(FreeParameters),
                _ => []
            };

        private static string AllocateName(string name, ISet<string> used)
        {
            var candidate = name;
            var suffix = 1;
            while (!used.Add(candidate))
                candidate = name + suffix++;
            return PluginServerIdentifier.Escape(candidate);
        }

        private static string ConstraintClause(string name, ITypeParameterSymbol parameter)
        {
            var constraints = new List<string>();
            if (parameter.HasUnmanagedTypeConstraint)
                constraints.Add("unmanaged");
            else if (parameter.HasValueTypeConstraint)
                constraints.Add("struct");
            else if (parameter.HasReferenceTypeConstraint)
                constraints.Add(parameter.ReferenceTypeConstraintNullableAnnotation == NullableAnnotation.Annotated ? "class?" : "class");
            if (parameter.HasNotNullConstraint)
                constraints.Add("notnull");
            constraints.AddRange(parameter.ConstraintTypes.Select(MergeableIrContractNames.TypeSource));
            if (parameter.HasConstructorConstraint)
                constraints.Add("new()");
            return constraints.Count == 0 ? string.Empty : "where " + name + " : " + string.Join(", ", constraints);
        }
    }
}
