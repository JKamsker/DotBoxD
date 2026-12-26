using DotBoxD.Kernels.Model;

namespace DotBoxD.Kernels.Validation;

/// <summary>
/// Rejects modules whose static call chain is deeper than <see cref="MaxStaticCallDepth"/> before any recursive
/// analysis runs. Function analysis and compilation follow calls recursively, so an untrusted package with a long
/// chain <c>f0 -&gt; f1 -&gt; ... -&gt; fN</c> would otherwise overflow the host's stack while it is being validated,
/// which no budget can catch. The depth is computed without recursion over the call graph; cycles are left to the
/// function analyzer, which reports them as <c>E-CALL-RECURSION</c>.
/// </summary>
internal static class CallDepthValidator
{
    /// <summary>Longest allowed chain of nested module-function calls, counting the outermost function.</summary>
    public const int MaxStaticCallDepth = 256;

    public static void Validate(
        SandboxModule module,
        List<SandboxDiagnostic> diagnostics,
        CancellationToken cancellationToken)
    {
        var calls = CallGraph(module, cancellationToken);
        var depth = new Dictionary<string, int>(calls.Count, StringComparer.Ordinal);
        var onStack = new HashSet<string>(StringComparer.Ordinal);
        var stack = new Stack<(string Function, int Next)>();
        foreach (var root in calls.Keys)
        {
            if (depth.ContainsKey(root))
            {
                continue;
            }

            stack.Push((root, 0));
            onStack.Add(root);
            while (stack.Count > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var (function, next) = stack.Pop();
                var callees = calls[function];
                if (next < callees.Count)
                {
                    stack.Push((function, next + 1));
                    var callee = callees[next];
                    if (!depth.ContainsKey(callee) && onStack.Add(callee))
                    {
                        stack.Push((callee, 0));
                    }

                    continue;
                }

                var deepest = 0;
                foreach (var callee in callees)
                {
                    deepest = Math.Max(deepest, depth.GetValueOrDefault(callee));
                }

                depth[function] = deepest + 1;
                onStack.Remove(function);
                if (deepest + 1 > MaxStaticCallDepth)
                {
                    diagnostics.Add(new SandboxDiagnostic(
                        "E-CALL-DEPTH",
                        $"function '{function}' starts a call chain deeper than {MaxStaticCallDepth} functions"));
                    return;
                }
            }
        }
    }

    private static Dictionary<string, List<string>> CallGraph(SandboxModule module, CancellationToken cancellationToken)
    {
        var calls = new Dictionary<string, List<string>>(module.Functions.Count, StringComparer.Ordinal);
        foreach (var function in module.Functions)
        {
            calls.TryAdd(function.Id, []);
        }

        foreach (var function in module.Functions)
        {
            var callees = calls[function.Id];
            CollectBlock(function.Body, calls, callees, cancellationToken);
        }

        return calls;
    }

    // Statement and expression nesting is bounded by ModuleBudgetValidator, which runs first.
    private static void CollectBlock(
        IReadOnlyList<Statement> block,
        Dictionary<string, List<string>> calls,
        List<string> callees,
        CancellationToken cancellationToken)
    {
        ModuleWalk.Enter(cancellationToken);
        foreach (var statement in block)
        {
            switch (statement)
            {
                case AssignmentStatement assignment:
                    CollectExpression(assignment.Value, calls, callees, cancellationToken);
                    break;
                case ReturnStatement ret:
                    CollectExpression(ret.Value, calls, callees, cancellationToken);
                    break;
                case ExpressionStatement expression:
                    CollectExpression(expression.Value, calls, callees, cancellationToken);
                    break;
                case IfStatement branch:
                    CollectExpression(branch.Condition, calls, callees, cancellationToken);
                    CollectBlock(branch.Then, calls, callees, cancellationToken);
                    CollectBlock(branch.Else, calls, callees, cancellationToken);
                    break;
                case WhileStatement loop:
                    CollectExpression(loop.Condition, calls, callees, cancellationToken);
                    CollectBlock(loop.Body, calls, callees, cancellationToken);
                    break;
                case ForRangeStatement range:
                    CollectExpression(range.Start, calls, callees, cancellationToken);
                    CollectExpression(range.End, calls, callees, cancellationToken);
                    CollectBlock(range.Body, calls, callees, cancellationToken);
                    break;
            }
        }
    }

    private static void CollectExpression(
        Expression expression,
        Dictionary<string, List<string>> calls,
        List<string> callees,
        CancellationToken cancellationToken)
    {
        ModuleWalk.Enter(cancellationToken);
        switch (expression)
        {
            case CallExpression call:
                foreach (var argument in call.Arguments)
                {
                    CollectExpression(argument, calls, callees, cancellationToken);
                }

                if (calls.ContainsKey(call.Name))
                {
                    callees.Add(call.Name);
                }

                break;
            case UnaryExpression unary:
                CollectExpression(unary.Operand, calls, callees, cancellationToken);
                break;
            case BinaryExpression binary:
                CollectExpression(binary.Left, calls, callees, cancellationToken);
                CollectExpression(binary.Right, calls, callees, cancellationToken);
                break;
        }
    }
}
