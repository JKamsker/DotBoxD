using System.Globalization;
using DotBoxD.Kernels;

namespace DotBoxD.Abstractions;

/// <summary>
/// Moves one step's IR into a composed function: the step's <c>$dotboxd.current</c> placeholder becomes the running
/// value's variable, and every local the step's prefix assigns gets a name of its own, so two steps can use the same
/// local names.
/// </summary>
internal sealed class LoweredPipelineStepRewriter
{
    private const string CurrentPlaceholder = "$dotboxd.current";

    private readonly string _current;
    private readonly Dictionary<string, string> _locals = new(StringComparer.Ordinal);

    private LoweredPipelineStepRewriter(LoweredPipelineStep step, int index, string current)
    {
        _current = current;
        CollectLocals(step.Prefix, index);
    }

    /// <summary>Adds the step's prefix to <paramref name="body"/> and returns its value.</summary>
    public static Expression AppendTo(List<Statement> body, LoweredPipelineStep step, int index, string current)
    {
        var rewriter = new LoweredPipelineStepRewriter(step, index, current);
        body.AddRange(rewriter.Rewrite(step.Prefix));
        return rewriter.Rewrite(step.Value);
    }

    private void CollectLocals(IReadOnlyList<Statement> statements, int index)
    {
        foreach (var statement in statements)
        {
            switch (statement)
            {
                case AssignmentStatement assignment:
                    AddLocal(assignment.Name, index);
                    break;
                case ForRangeStatement loop:
                    AddLocal(loop.LocalName, index);
                    CollectLocals(loop.Body, index);
                    break;
                case WhileStatement loop:
                    CollectLocals(loop.Body, index);
                    break;
                case IfStatement branch:
                    CollectLocals(branch.Then, index);
                    CollectLocals(branch.Else, index);
                    break;
            }
        }
    }

    private void AddLocal(string name, int index)
    {
        if (string.Equals(name, CurrentPlaceholder, StringComparison.Ordinal))
        {
            throw new NotSupportedException(
                $"step {index} assigns the '{CurrentPlaceholder}' placeholder; a step yields its result through Value.");
        }

        _locals[name] = "step" + index.ToString(CultureInfo.InvariantCulture) + "." + name;
    }

    private Statement[] Rewrite(IReadOnlyList<Statement> statements)
    {
        var rewritten = new Statement[statements.Count];
        for (var i = 0; i < rewritten.Length; i++)
        {
            rewritten[i] = Rewrite(statements[i]);
        }

        return rewritten;
    }

    private Statement Rewrite(Statement statement)
        => statement switch
        {
            AssignmentStatement assignment => new AssignmentStatement(
                _locals[assignment.Name], Rewrite(assignment.Value), assignment.Span),
            ExpressionStatement expression => new ExpressionStatement(Rewrite(expression.Value), expression.Span),
            IfStatement branch => new IfStatement(
                Rewrite(branch.Condition), Rewrite(branch.Then), Rewrite(branch.Else), branch.Span),
            WhileStatement loop => new WhileStatement(Rewrite(loop.Condition), Rewrite(loop.Body), loop.Span),
            ForRangeStatement loop => new ForRangeStatement(
                _locals[loop.LocalName], Rewrite(loop.Start), Rewrite(loop.End), Rewrite(loop.Body), loop.Span),
            ContinueStatement or BreakStatement => statement,
            ReturnStatement => throw new NotSupportedException(
                "a step's prefix cannot return; a step yields its result through Value."),
            _ => throw new NotSupportedException(
                $"the composer cannot rewrite a '{statement.GetType().Name}' prefix statement.")
        };

    private Expression Rewrite(Expression expression)
        => expression switch
        {
            VariableExpression variable => new VariableExpression(VariableName(variable.Name), variable.Span),
            LiteralExpression => expression,
            UnaryExpression unary => new UnaryExpression(unary.Operator, Rewrite(unary.Operand), unary.Span),
            BinaryExpression binary => new BinaryExpression(
                Rewrite(binary.Left), binary.Operator, Rewrite(binary.Right), binary.Span),
            CallExpression call => new CallExpression(
                call.Name, call.Arguments.Select(Rewrite).ToArray(), call.GenericType, call.Span),
            _ => throw new NotSupportedException(
                $"the composer cannot rewrite a '{expression.GetType().Name}' fragment expression.")
        };

    private string VariableName(string name)
    {
        if (string.Equals(name, CurrentPlaceholder, StringComparison.Ordinal))
        {
            return _current;
        }

        return _locals.TryGetValue(name, out var local)
            ? local
            : throw new NotSupportedException(
                $"a fragment expression may only reference the '{CurrentPlaceholder}' placeholder or a local its own " +
                $"prefix assigns, not the variable '{name}'.");
    }
}
