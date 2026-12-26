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
    private readonly Stack<(object Node, int Depth)> _pending = new();
    private readonly Stack<(SandboxType Type, int Depth)> _pendingTypes = new();
    private readonly PreparationBudget _budget;

    private ModuleBudgetValidator(CancellationToken cancellationToken) => _budget = new PreparationBudget(cancellationToken);

    /// <summary>Adds at most one diagnostic; a module without one is safe to walk recursively.</summary>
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
        _budget.AddText(module.Id);
        foreach (var request in module.CapabilityRequests)
        {
            if (_budget.Violation is not null)
            {
                break;
            }

            _budget.AddNode();
            _budget.AddText(request?.Id);
            _budget.AddText(request?.Reason);
        }

        foreach (var item in module.Metadata)
        {
            if (_budget.Violation is not null)
            {
                break;
            }

            _budget.AddNode();
            _budget.AddText(item.Key);
            _budget.AddText(item.Value);
        }

        foreach (var function in module.Functions)
        {
            if (_budget.Violation is { } exceeded)
            {
                return exceeded;
            }

            _budget.AddNode();
            if (function is not null && CheckFunction(function) is { } violation)
            {
                return violation;
            }
        }

        return _budget.Violation;
    }

    private SandboxDiagnostic? CheckFunction(SandboxFunction function)
    {
        _budget.AddText(function.Id);
        Push(function.ReturnType, depth: 1);
        foreach (var parameter in function.Parameters)
        {
            if (_budget.Violation is not null)
            {
                break;
            }

            _budget.AddNode();
            _budget.AddText(parameter?.Name);
            Push(parameter?.Type, depth: 1);
        }

        PushAll(function.Body, depth: 1);
        while (_budget.Violation is null && _pending.TryPop(out var current))
        {
            if (!_budget.IsExceededAt(current.Depth))
            {
                Expand(current.Node, current.Depth + 1);
            }
        }

        return _budget.Violation;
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
                ExpandType(type, depth);
                break;
        }
    }

    private void ExpandType(SandboxType root, int depth)
    {
        var size = 1;
        _pendingTypes.Clear();
        _pendingTypes.Push((root, depth));
        while (_pendingTypes.TryPop(out var current) && !_budget.IsExceededAt(current.Depth))
        {
            size += current.Type.Arguments.Count;
            if (size > TypeSize.MaxNodes)
            {
                _budget.Violation = TypeSize.TooLarge();
                return;
            }

            if (current.Type.Name?.Length > TypeSize.MaxNameLength)
            {
                _budget.Violation = TypeSize.NameTooLong();
                return;
            }

            _budget.AddText(current.Type.Name);
            foreach (var argument in current.Type.Arguments)
            {
                _budget.AddNode();
                _pendingTypes.Push((argument, current.Depth + 1));
            }
        }
    }

    private void ExpandStatement(Statement statement, int depth)
    {
        switch (statement)
        {
            case AssignmentStatement assignment:
                _budget.AddText(assignment.Name);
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
                _budget.AddText(range.LocalName);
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
                _budget.AddText(variable.Name);
                break;
            case UnaryExpression unary:
                _budget.AddText(unary.Operator);
                Push(unary.Operand, depth);
                break;
            case BinaryExpression binary:
                _budget.AddText(binary.Operator);
                Push(binary.Left, depth);
                Push(binary.Right, depth);
                break;
            case CallExpression call:
                _budget.AddText(call.Name);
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
                _budget.AddText(text.Value);
                break;
            case OpaqueIdValue id:
                _budget.AddText(id.TypeName);
                _budget.AddText(id.Value);
                break;
            case SandboxPathValue path:
                _budget.AddText(path.Value?.RelativePath);
                break;
            case SandboxUriValue uri:
                _budget.AddText(uri.Value?.Value);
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
                    if (_budget.Violation is not null)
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
        for (var i = 0; i < nodes.Count && _budget.Violation is null; i++)
        {
            Push(nodes[i], depth);
        }
    }

    private void Push(object? node, int depth)
    {
        _budget.AddNode();
        if (node is not null)
        {
            _pending.Push((node, depth));
        }
    }
}
