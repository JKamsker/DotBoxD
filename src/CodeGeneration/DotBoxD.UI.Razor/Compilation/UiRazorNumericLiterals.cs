using System.Xml.Linq;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace DotBoxD.UI.Razor;

internal static class UiRazorNumericLiterals
{
    public static double? Read(XAttribute? attribute)
        => attribute is not null && TryRead(attribute.Value, out var number) ? number : null;

    public static bool TryRead(string value, out double number)
    {
        number = 0;
        var syntax = SyntaxFactory.ParseExpression(value);
        if (syntax.ContainsDiagnostics)
        { return false; }
        var negative = syntax is PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.UnaryMinusExpression };
        var expression = negative ? ((PrefixUnaryExpressionSyntax)syntax).Operand : syntax;
        if (expression is not LiteralExpressionSyntax { RawKind: (int)SyntaxKind.NumericLiteralExpression } literal)
        { return false; }
        number = Convert.ToDouble(literal.Token.Value, System.Globalization.CultureInfo.InvariantCulture);
        if (negative)
        { number = -number; }
        return !double.IsNaN(number) && !double.IsInfinity(number);
    }
}
