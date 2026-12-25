using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Kernels.Sandbox.Values;

namespace DotBoxD.Kernels.Validation;

/// <summary>
/// Bounds a module's nesting, node count and text before anything else walks it. JSON import has limits of its own,
/// but a module built in memory has none, and no fuel applies before a plan exists. Every later step of preparation
/// is recursive, so without this a deep module overflows the host's stack. A node that is reachable along several
/// paths counts once per path, because that is how often the later steps visit it: a few dozen objects that share
/// their children can otherwise stand for more nodes than could ever be visited.
/// </summary>
/// <remarks>This walk is iterative and tolerates nulls, which later validators report.</remarks>
internal sealed class ModuleBudgetValidator
{
    /// <summary>Deepest allowed nesting of statements, expressions, literal values and types in one function.</summary>
    public const int MaxNesting = 512;

    /// <summary>
    /// Most nodes a module may have. Equals the JSON import's token limit; each imported node takes at least one
    /// token, so this never refuses a module that JSON import accepts.
    /// </summary>
    public const int MaxNodes = 100_000;

    /// <summary>Most characters of names and text a module may have, twice what JSON import accepts.</summary>
    public const int MaxTextLength = 1_048_576;

    private const int CancellationInterval = 1024;

    private readonly Stack<(object Node, int Depth)> _pending = new();
    private readonly CancellationToken _cancellationToken;
    private int _nodes;
    private long _text;

    private ModuleBudgetValidator(CancellationToken cancellationToken) => _cancellationToken = cancellationToken;

    public static void Validate(
        SandboxModule module,
        List<SandboxDiagnostic> diagnostics,
        CancellationToken cancellationToken)
    {
        if (new ModuleBudgetValidator(cancellationToken).Check(module) is { } violation)
        {
            diagnostics.Add(violation);
        }
    }

    private SandboxDiagnostic? Check(SandboxModule module)
    {
        AddText(module.Id);
        foreach (var request in module.CapabilityRequests)
        {
            AddNode();
            AddText(request?.Id);
            AddText(request?.Reason);
        }

        foreach (var item in module.Metadata)
        {
            AddNode();
            AddText(item.Key);
            AddText(item.Value);
        }

        foreach (var function in module.Functions)
        {
            if (Exceeded() is { } exceeded)
            {
                return exceeded;
            }

            AddNode();
            if (function is not null && CheckFunction(function) is { } violation)
            {
                return violation;
            }
        }

        return Exceeded();
    }

    private SandboxDiagnostic? CheckFunction(SandboxFunction function)
    {
        AddText(function.Id);
        Push(function.ReturnType, depth: 1);
        foreach (var parameter in function.Parameters)
        {
            AddNode();
            AddText(parameter?.Name);
            Push(parameter?.Type, depth: 1);
        }

        PushAll(function.Body, depth: 1);
        while (Exceeded() is null && _pending.TryPop(out var current))
        {
            if (current.Depth > MaxNesting)
            {
                return new SandboxDiagnostic(
                    "E-IR-DEPTH", $"function nests statements, expressions, literals or types deeper than {MaxNesting} levels");
            }

            Expand(current.Node, current.Depth + 1);
        }

        return Exceeded();
    }

    private SandboxDiagnostic? Exceeded()
    {
        if (_nodes > MaxNodes)
        {
            return new SandboxDiagnostic(
                "E-IR-LIMIT", $"module has more than {MaxNodes} nodes, counting a shared node each time it is used");
        }

        return _text > MaxTextLength
            ? new SandboxDiagnostic(
                "E-IR-LIMIT",
                $"module has more than {MaxTextLength} characters of names and text, counting shared text each time it is used")
            : null;
    }

    private void Expand(object node, int depth)
    {
        switch (node)
        {
            case Statement statement:
                ExpandStatement(statement, depth);
                break;
            case Expression expression:
                ExpandExpression(expression, depth);
                break;
            case SandboxValue value:
                ExpandValue(value, depth);
                break;
            case SandboxType type:
                AddText(type.Name);
                PushAll(type.Arguments, depth);
                break;
        }
    }

    private void ExpandStatement(Statement statement, int depth)
    {
        switch (statement)
        {
            case AssignmentStatement assignment:
                AddText(assignment.Name);
                Push(assignment.Value, depth);
                break;
            case ReturnStatement ret:
                Push(ret.Value, depth);
                break;
            case ExpressionStatement expression:
                Push(expression.Value, depth);
                break;
            case IfStatement branch:
                Push(branch.Condition, depth);
                PushAll(branch.Then, depth);
                PushAll(branch.Else, depth);
                break;
            case WhileStatement loop:
                Push(loop.Condition, depth);
                PushAll(loop.Body, depth);
                break;
            case ForRangeStatement range:
                AddText(range.LocalName);
                Push(range.Start, depth);
                Push(range.End, depth);
                PushAll(range.Body, depth);
                break;
        }
    }

    private void ExpandExpression(Expression expression, int depth)
    {
        switch (expression)
        {
            case LiteralExpression literal:
                Push(literal.Value, depth);
                break;
            case VariableExpression variable:
                AddText(variable.Name);
                break;
            case UnaryExpression unary:
                AddText(unary.Operator);
                Push(unary.Operand, depth);
                break;
            case BinaryExpression binary:
                AddText(binary.Operator);
                Push(binary.Left, depth);
                Push(binary.Right, depth);
                break;
            case CallExpression call:
                AddText(call.Name);
                if (call.GenericType is { } genericType)
                {
                    Push(genericType, depth);
                }

                PushAll(call.Arguments, depth);
                break;
        }
    }

    private void ExpandValue(SandboxValue value, int depth)
    {
        switch (value)
        {
            case StringValue text:
                AddText(text.Value);
                break;
            case OpaqueIdValue id:
                AddText(id.TypeName);
                AddText(id.Value);
                break;
            case SandboxPathValue path:
                AddText(path.Value?.RelativePath);
                break;
            case SandboxUriValue uri:
                AddText(uri.Value?.Value);
                break;
            case ListValue list:
                Push(list.ItemType, depth);
                PushAll(list.Values, depth);
                break;
            case RecordValue record:
                PushAll(record.Fields, depth);
                break;
            case MapValue map:
                Push(map.KeyType, depth);
                Push(map.ValueType, depth);
                foreach (var entry in map.Values)
                {
                    if (_nodes > MaxNodes)
                    {
                        break;
                    }

                    Push(entry.Key, depth);
                    Push(entry.Value, depth);
                }

                break;
        }
    }

    // Stops once the budget is spent: the caller is about to refuse the module, so the rest need not be queued.
    private void PushAll<T>(IReadOnlyList<T> nodes, int depth)
        where T : class
    {
        for (var i = 0; i < nodes.Count && _nodes <= MaxNodes; i++)
        {
            Push(nodes[i], depth);
        }
    }

    private void Push(object? node, int depth)
    {
        AddNode();
        if (node is not null)
        {
            _pending.Push((node, depth));
        }
    }

    private void AddNode()
    {
        if (++_nodes % CancellationInterval == 0)
        {
            _cancellationToken.ThrowIfCancellationRequested();
        }
    }

    private void AddText(string? text) => _text += text?.Length ?? 0;
}
