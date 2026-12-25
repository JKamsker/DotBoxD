namespace DotBoxD.Plugins.Inspection;

/// <summary>Walks a module iteratively, so nesting depth cannot exhaust the stack.</summary>
internal static class LoweredOperationCollector
{
    public const string CallKind = "call";

    public static IReadOnlyList<LoweredOperation> Collect(SandboxModule module, int limit, out bool truncated)
    {
        var operations = new List<LoweredOperation>();
        var pending = new Stack<(object? Node, int Depth)>();
        foreach (var function in module.Functions.OfType<SandboxFunction>())
        {
            PushAll(pending, function.Body, 0);
            while (pending.TryPop(out var next))
            {
                if (next.Node is null)
                {
                    continue;
                }

                if (operations.Count == limit)
                {
                    truncated = true;
                    return operations.AsReadOnly();
                }

                operations.Add(next.Node is Statement statement
                    ? Visit(pending, function.Id, statement, next.Depth)
                    : Visit(pending, function.Id, (Expression)next.Node, next.Depth));
            }
        }

        truncated = false;
        return operations.AsReadOnly();
    }

    // Children are pushed in reverse so they pop in evaluation order.
    private static LoweredOperation Visit(Stack<(object?, int)> pending, string function, Statement statement, int depth)
    {
        var child = depth + 1;
        switch (statement)
        {
            case AssignmentStatement set:
                pending.Push((set.Value, child));
                return new(function, "set", set.Name, depth, set.Span);
            case ReturnStatement returned:
                pending.Push((returned.Value, child));
                return new(function, "return", "", depth, returned.Span);
            case ExpressionStatement expression:
                pending.Push((expression.Value, child));
                return new(function, "expr", "", depth, expression.Span);
            case IfStatement conditional:
                PushAll(pending, conditional.Else, child);
                PushAll(pending, conditional.Then, child);
                pending.Push((conditional.Condition, child));
                return new(function, "if", "", depth, conditional.Span);
            case WhileStatement loop:
                PushAll(pending, loop.Body, child);
                pending.Push((loop.Condition, child));
                return new(function, "while", "", depth, loop.Span);
            case ForRangeStatement range:
                PushAll(pending, range.Body, child);
                pending.Push((range.End, child));
                pending.Push((range.Start, child));
                return new(function, "forRange", range.LocalName, depth, range.Span);
            case ContinueStatement:
                return new(function, "continue", "", depth, statement.Span);
            case BreakStatement:
                return new(function, "break", "", depth, statement.Span);
            default:
                return new(function, statement.GetType().Name, "", depth, statement.Span);
        }
    }

    private static LoweredOperation Visit(Stack<(object?, int)> pending, string function, Expression expression, int depth)
    {
        var child = depth + 1;
        switch (expression)
        {
            case UnaryExpression unary:
                pending.Push((unary.Operand, child));
                return new(function, "unary", unary.Operator, depth, unary.Span);
            case BinaryExpression binary:
                pending.Push((binary.Right, child));
                pending.Push((binary.Left, child));
                return new(function, "binary", binary.Operator, depth, binary.Span);
            case CallExpression call:
                PushAll(pending, call.Arguments, child);
                return new(function, CallKind, call.Name, depth, call.Span);
            case VariableExpression variable:
                return new(function, "var", variable.Name, depth, variable.Span);
            case LiteralExpression literal:
                return new(function, "literal", literal.Value?.Type.ToString() ?? "", depth, literal.Span);
            default:
                return new(function, expression.GetType().Name, "", depth, expression.Span);
        }
    }

    private static void PushAll<T>(Stack<(object?, int)> pending, IReadOnlyList<T> nodes, int depth)
        where T : class
    {
        for (var index = nodes.Count - 1; index >= 0; index--)
        {
            pending.Push((nodes[index], depth));
        }
    }
}
