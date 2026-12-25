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

        // For "(value)" and "value!" the operation's syntax is the inner expression, not the argument.
        return operation.Arguments.FirstOrDefault(argument =>
                argument.ArgumentKind == ArgumentKind.Explicit &&
                SymbolEqualityComparer.Default.Equals(argument.Parameter, parameter))?
            .Syntax.AncestorsAndSelf().OfType<ArgumentSyntax>()
            .FirstOrDefault(argument => argument.Parent == invocation.ArgumentList);
    }

    public static bool IsManual(ArgumentSyntax? argument)
        => argument is not null && !IsDefault(argument.Expression);

    public static bool IsOptionalNullDefault(IParameterSymbol parameter)
        => parameter is { IsOptional: true, HasExplicitDefaultValue: true, ExplicitDefaultValue: null };

    private static bool IsDefault(ExpressionSyntax expression)
    {
        return expression switch
        {
            ParenthesizedExpressionSyntax parenthesized => IsDefault(parenthesized.Expression),
            CastExpressionSyntax cast => IsDefault(cast.Expression),
            PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.SuppressNullableWarningExpression } suppressed =>
                IsDefault(suppressed.Operand),
            DefaultExpressionSyntax => true,
            _ => expression.IsKind(SyntaxKind.NullLiteralExpression) ||
                 expression.IsKind(SyntaxKind.DefaultLiteralExpression)
        };
    }
}
