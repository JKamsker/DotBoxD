using DotBoxD.Kernels.Model;

namespace DotBoxD.Kernels.Validation.Internal;

using DotBoxD.Kernels;

internal static class IrNullValidator
{
    public static void Scan(Statement? statement, List<SandboxDiagnostic> diagnostics, CancellationToken cancellationToken)
        => ScanStatement(statement, "function body entry", diagnostics, new SourceSpan(0, 0), cancellationToken);

    private static void ScanStatement(
        Statement? statement,
        string location,
        List<SandboxDiagnostic> diagnostics,
        SourceSpan fallbackSpan,
        CancellationToken cancellationToken)
    {
        ModuleWalk.Enter(cancellationToken);
        if (statement is null)
        {
            AddNull(location, diagnostics, fallbackSpan);
            return;
        }

        switch (statement)
        {
            case AssignmentStatement assignment:
                ScanExpression(assignment.Value, "assignment value", diagnostics, assignment.Span, cancellationToken);
                break;
            case ReturnStatement ret:
                ScanExpression(ret.Value, "return value", diagnostics, ret.Span, cancellationToken);
                break;
            case ExpressionStatement expr:
                ScanExpression(expr.Value, "expression statement value", diagnostics, expr.Span, cancellationToken);
                break;
            case IfStatement branch:
                ScanExpression(branch.Condition, "if condition", diagnostics, branch.Span, cancellationToken);
                ScanBlock(branch.Then, "if then block", diagnostics, branch.Span, cancellationToken);
                ScanBlock(branch.Else, "if else block", diagnostics, branch.Span, cancellationToken);
                break;
            case WhileStatement loop:
                ScanExpression(loop.Condition, "while condition", diagnostics, loop.Span, cancellationToken);
                ScanBlock(loop.Body, "while body block", diagnostics, loop.Span, cancellationToken);
                break;
            case ForRangeStatement range:
                ScanExpression(range.Start, "for range start", diagnostics, range.Span, cancellationToken);
                ScanExpression(range.End, "for range end", diagnostics, range.Span, cancellationToken);
                ScanBlock(range.Body, "for range body block", diagnostics, range.Span, cancellationToken);
                break;
            case BreakStatement:
            case ContinueStatement:
                break;
            default:
                // Future statement nodes with nested members must add explicit null scanning.
                break;
        }
    }

    private static void ScanBlock(
        IReadOnlyList<Statement> block,
        string location,
        List<SandboxDiagnostic> diagnostics,
        SourceSpan fallbackSpan,
        CancellationToken cancellationToken)
    {
        for (var i = 0; i < block.Count; i++)
        {
            ScanStatement(block[i], $"{location} entry", diagnostics, fallbackSpan, cancellationToken);
        }
    }

    private static void ScanExpression(
        Expression? expression,
        string location,
        List<SandboxDiagnostic> diagnostics,
        SourceSpan fallbackSpan,
        CancellationToken cancellationToken)
    {
        ModuleWalk.Enter(cancellationToken);
        if (expression is null)
        {
            AddNull(location, diagnostics, fallbackSpan);
            return;
        }

        switch (expression)
        {
            case UnaryExpression unary:
                ScanExpression(unary.Operand, "unary operand", diagnostics, unary.Span, cancellationToken);
                break;
            case BinaryExpression binary:
                ScanExpression(binary.Left, "binary left operand", diagnostics, binary.Span, cancellationToken);
                ScanExpression(binary.Right, "binary right operand", diagnostics, binary.Span, cancellationToken);
                break;
            case CallExpression call:
                for (var i = 0; i < call.Arguments.Count; i++)
                {
                    ScanExpression(call.Arguments[i], "call argument", diagnostics, call.Span, cancellationToken);
                }

                break;
            case LiteralExpression { Value: null } literal:
                AddNull("literal value", diagnostics, literal.Span);
                break;
            case LiteralExpression:
            case VariableExpression:
                break;
            default:
                // Future expression nodes with nested members must add explicit null scanning.
                break;
        }
    }

    private static void AddNull(string location, List<SandboxDiagnostic> diagnostics, SourceSpan span)
        => diagnostics.Add(new SandboxDiagnostic("E-IR-NULL", $"{location} must not be null", Span: span));
}
