using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace DotBoxD.Plugins.Analyzer.Analysis.Lowering.Expressions;

internal static partial class DotBoxDRecordCreationExpressionLowerer
{
    // The constructor a creation binds to. A chain on a registry this generator emits (for example
    // `server.Subscriptions.On<E>()` of a same-compilation [GeneratePluginServer]) is analyzed before that registry
    // type exists, so the lambda parameter and every argument derived from it bind to error types and overload
    // resolution reports no symbol. In that case only, the constructor is chosen by shape: the one accessible,
    // non-copy constructor whose arity and argument names match. Field types are still checked afterwards against
    // the lowered manifest types, so a wrong guess fails closed instead of producing a mistyped record.
    private static IMethodSymbol? ResolveConstructor(
        BaseObjectCreationExpressionSyntax creation,
        DotBoxDExpressionLoweringContext context)
    {
        var info = context.SemanticModel.GetSymbolInfo(creation, context.CancellationToken);
        if (info.Symbol is IMethodSymbol { MethodKind: MethodKind.Constructor } bound)
        {
            return bound;
        }

        if (creation is not ObjectCreationExpressionSyntax explicitCreation ||
            !HasUnboundArgument(creation, context) ||
            context.SemanticModel.GetSymbolInfo(explicitCreation.Type, context.CancellationToken).Symbol
                is not INamedTypeSymbol type)
        {
            return null;
        }

        var arguments = creation.ArgumentList?.Arguments ?? default;
        IMethodSymbol? match = null;
        foreach (var constructor in type.InstanceConstructors)
        {
            if (!IsShapeMatch(constructor, type, arguments, creation.SpanStart, context.SemanticModel))
            {
                continue;
            }

            if (match is not null)
            {
                return null;
            }

            match = constructor;
        }

        return match;
    }

    private static bool HasUnboundArgument(
        BaseObjectCreationExpressionSyntax creation,
        DotBoxDExpressionLoweringContext context)
    {
        foreach (var argument in creation.ArgumentList?.Arguments ?? default)
        {
            if (context.SemanticModel.GetTypeInfo(argument.Expression, context.CancellationToken).Type
                is null or { TypeKind: TypeKind.Error })
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsShapeMatch(
        IMethodSymbol constructor,
        INamedTypeSymbol type,
        SeparatedSyntaxList<ArgumentSyntax> arguments,
        int position,
        SemanticModel semanticModel)
    {
        if (constructor.Parameters.Length != arguments.Count ||
            !semanticModel.IsAccessible(position, constructor) ||
            IsCopyConstructor(constructor, type))
        {
            return false;
        }

        for (var i = 0; i < arguments.Count; i++)
        {
            if (ParameterIndex(constructor, arguments[i], i) < 0)
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsCopyConstructor(IMethodSymbol constructor, INamedTypeSymbol type)
        => constructor.Parameters.Length == 1 &&
           SymbolEqualityComparer.Default.Equals(constructor.Parameters[0].Type, type);
}
