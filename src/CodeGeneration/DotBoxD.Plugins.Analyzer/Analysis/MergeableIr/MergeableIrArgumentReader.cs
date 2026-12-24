using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace DotBoxD.Plugins.Analyzer.Analysis.MergeableIr;

internal static class MergeableIrArgumentReader
{
    public static ArgumentSyntax? For(
        InvocationExpressionSyntax invocation,
        SemanticModel model,
        IParameterSymbol parameter)
    {
        if (model.GetOperation(invocation) is not IInvocationOperation operation)
        {
            return null;
        }

        return operation.Arguments.FirstOrDefault(argument =>
            SymbolEqualityComparer.Default.Equals(argument.Parameter, parameter))?.Syntax as ArgumentSyntax;
    }

    public static bool IsManual(ArgumentSyntax? argument)
        => argument is not null && !IsDefault(argument.Expression);

    public static bool IsOptionalNullDefault(IParameterSymbol parameter)
        => parameter is { IsOptional: true, HasExplicitDefaultValue: true, ExplicitDefaultValue: null };

    private static bool IsDefault(ExpressionSyntax expression)
    {
        while (expression is ParenthesizedExpressionSyntax or CastExpressionSyntax)
        {
            expression = expression switch
            {
                ParenthesizedExpressionSyntax parenthesized => parenthesized.Expression,
                CastExpressionSyntax cast => cast.Expression,
                _ => expression
            };
        }

        return expression.IsKind(SyntaxKind.NullLiteralExpression) ||
               expression.IsKind(SyntaxKind.DefaultLiteralExpression) ||
               expression is DefaultExpressionSyntax;
    }
}
