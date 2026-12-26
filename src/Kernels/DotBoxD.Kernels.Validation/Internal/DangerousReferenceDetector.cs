using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Sandbox;

namespace DotBoxD.Kernels.Validation.Internal;

using DotBoxD.Kernels;

internal static class DangerousReferenceDetector
{
    public static bool IsDangerousReference(string value)
        => SandboxDescriptorGuards.ContainsForbiddenDescriptor(value);

    public static void Scan(Statement statement, List<SandboxDiagnostic> diagnostics, CancellationToken cancellationToken)
    {
        ModuleWalk.Enter(cancellationToken);
        switch (statement)
        {
            case AssignmentStatement assignment:
                Check(assignment.Name, diagnostics, assignment.Span);
                Scan(assignment.Value, diagnostics, cancellationToken);
                break;
            case ReturnStatement ret:
                Scan(ret.Value, diagnostics, cancellationToken);
                break;
            case ExpressionStatement expr:
                Scan(expr.Value, diagnostics, cancellationToken);
                break;
            case IfStatement branch:
                Scan(branch.Condition, diagnostics, cancellationToken);
                ScanStatements(branch.Then, diagnostics, cancellationToken);
                ScanStatements(branch.Else, diagnostics, cancellationToken);
                break;
            case WhileStatement loop:
                Scan(loop.Condition, diagnostics, cancellationToken);
                ScanStatements(loop.Body, diagnostics, cancellationToken);
                break;
            case ForRangeStatement range:
                Check(range.LocalName, diagnostics, range.Span);
                Scan(range.Start, diagnostics, cancellationToken);
                Scan(range.End, diagnostics, cancellationToken);
                ScanStatements(range.Body, diagnostics, cancellationToken);
                break;
        }
    }

    private static void Scan(Expression expression, List<SandboxDiagnostic> diagnostics, CancellationToken cancellationToken)
    {
        ModuleWalk.Enter(cancellationToken);
        switch (expression)
        {
            case LiteralExpression literal:
                CheckLiteral(literal, diagnostics);
                break;
            case VariableExpression variable:
                Check(variable.Name, diagnostics, variable.Span);
                break;
            case UnaryExpression unary:
                Scan(unary.Operand, diagnostics, cancellationToken);
                break;
            case BinaryExpression binary:
                Scan(binary.Left, diagnostics, cancellationToken);
                Scan(binary.Right, diagnostics, cancellationToken);
                break;
            case CallExpression call:
                Check(call.Name, diagnostics, call.Span);
                ScanExpressions(call.Arguments, diagnostics, cancellationToken);
                break;
        }
    }

    private static void ScanStatements(IReadOnlyList<Statement> statements, List<SandboxDiagnostic> diagnostics, CancellationToken cancellationToken)
    {
        for (var i = 0; i < statements.Count; i++)
        {
            Scan(statements[i], diagnostics, cancellationToken);
        }
    }

    private static void ScanExpressions(IReadOnlyList<Expression> expressions, List<SandboxDiagnostic> diagnostics, CancellationToken cancellationToken)
    {
        for (var i = 0; i < expressions.Count; i++)
        {
            Scan(expressions[i], diagnostics, cancellationToken);
        }
    }

    private static void Check(string? value, List<SandboxDiagnostic> diagnostics, SourceSpan span)
    {
        if (string.IsNullOrWhiteSpace(value) || ContainsControlCharacter(value))
        {
            diagnostics.Add(new SandboxDiagnostic(
                "E-IR-ID",
                "IR identifiers and call names must be non-empty and must not contain control characters",
                Span: span));
            return;
        }

        if (value.Length > MaxIdentifierLength)
        {
            diagnostics.Add(new SandboxDiagnostic(
                "E-IR-ID", $"IR identifiers and call names must not be longer than {MaxIdentifierLength} characters", Span: span));
            return;
        }

        if (IsDangerousReference(value))
        {
            diagnostics.Add(new SandboxDiagnostic("E-IR-CLR-REF", $"forbidden CLR reference '{value}'", Span: span));
        }
    }

    /// <summary>Longest module, function, parameter, local or call name a module may use.</summary>
    internal const int MaxIdentifierLength = 256;

    private static bool ContainsControlCharacter(string value)
    {
        for (var i = 0; i < value.Length; i++)
        {
            if (char.IsControl(value[i]))
            {
                return true;
            }
        }

        return false;
    }

    private static void CheckLiteral(LiteralExpression literal, List<SandboxDiagnostic> diagnostics)
    {
        if (LiteralValueSafety.ContainsDangerousReference(literal.Value))
        {
            diagnostics.Add(new SandboxDiagnostic("E-IR-CLR-REF", "forbidden CLR reference in literal", Span: literal.Span));
        }
    }
}
