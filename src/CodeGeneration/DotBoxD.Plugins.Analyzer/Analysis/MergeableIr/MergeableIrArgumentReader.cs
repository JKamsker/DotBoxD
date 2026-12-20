using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace DotBoxD.Plugins.Analyzer.Analysis.MergeableIr;

internal static class MergeableIrArgumentReader
{
    public static ArgumentSyntax? For(
        InvocationExpressionSyntax invocation,
        IMethodSymbol method,
        IParameterSymbol parameter)
    {
        var positionalIndex = 0;
        foreach (var argument in invocation.ArgumentList.Arguments)
        {
            var argumentParameter = argument.NameColon is { } name
                ? method.Parameters.FirstOrDefault(candidate =>
                    string.Equals(candidate.Name, name.Name.Identifier.ValueText, StringComparison.Ordinal))
                : positionalIndex < method.Parameters.Length
                    ? method.Parameters[positionalIndex]
                    : null;
            if (argument.NameColon is null)
            {
                positionalIndex++;
            }

            if (argumentParameter is not null &&
                SymbolEqualityComparer.Default.Equals(argumentParameter, parameter))
            {
                return argument;
            }
        }

        return null;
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
