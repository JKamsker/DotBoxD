using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Compiler.Emitters.Records;
using DotBoxD.Kernels.Sandbox;

namespace DotBoxD.Kernels.Compiler.Emitters;

using DotBoxD.Kernels;

internal sealed class LocalStackKindPlanner
{
    private static readonly HashSet<string> BoolBinaryOperators = new(StringComparer.Ordinal)
    {
        "&&", "||", "==", "!=", "<", "<=", ">", ">="
    };

    private readonly SandboxFunction _function;
    private readonly IBindingCatalog _bindings;
    private readonly IReadOnlyDictionary<string, FunctionAnalysis> _functionAnalysis;
    private readonly Dictionary<string, StackKind> _localKinds = new(StringComparer.Ordinal);
    private readonly RecordLocalTypes _recordLocals = new();

    public LocalStackKindPlanner(
        SandboxFunction function,
        IBindingCatalog bindings,
        IReadOnlyDictionary<string, FunctionAnalysis> functionAnalysis)
    {
        _function = function;
        _bindings = bindings;
        _functionAnalysis = functionAnalysis;
        InferLocalKinds();
    }

    public StackKind LocalKind(string name)
        => _localKinds.TryGetValue(name, out var kind) ? kind : StackKind.Boxed;

    public SandboxType? Infer(Expression expression)
        => Infer(expression, _localKinds);

    private SandboxType? Infer(Expression expression, IReadOnlyDictionary<string, StackKind> localKinds)
    {
        if (expression is LiteralExpression literal)
        {
            return literal.Value.Type;
        }

        if (expression is VariableExpression variable)
        {
            return InferVariableType(variable, localKinds);
        }

        if (expression is UnaryExpression unary)
        {
            return string.Equals(unary.Operator, "!", StringComparison.Ordinal)
                ? SandboxType.Bool
                : Infer(unary.Operand, localKinds);
        }

        if (expression is BinaryExpression binary)
        {
            return BoolBinaryOperators.Contains(binary.Operator)
                ? SandboxType.Bool
                : Infer(binary.Left, localKinds);
        }

        return expression is CallExpression call ? InferCallType(call, localKinds) : null;
    }

    private SandboxType? InferVariableType(
        VariableExpression variable,
        IReadOnlyDictionary<string, StackKind> localKinds)
        => localKinds.TryGetValue(variable.Name, out var kind) && TypeOf(kind) is { } type
            ? type
            : LocalSeedType(variable.Name) ?? _recordLocals.TypeOf(variable.Name);

    private void InferLocalKinds()
    {
        var candidates = new Dictionary<string, StackKind>(StringComparer.Ordinal);
        foreach (var parameter in _function.Parameters)
        {
            Observe(candidates, parameter.Name, KindOf(parameter.Type));
        }

        ScanLocalKinds(_function.Body, candidates);
        foreach (var pair in candidates)
        {
            if (pair.Value != StackKind.Boxed)
            {
                _localKinds[pair.Key] = pair.Value;
            }
        }
    }

    private void ScanLocalKinds(IReadOnlyList<Statement> statements, Dictionary<string, StackKind> candidates)
    {
        foreach (var statement in statements)
        {
            switch (statement)
            {
                case AssignmentStatement assignment:
                    var assignedType = Infer(assignment.Value, candidates);
                    _recordLocals.Observe(assignment.Name, assignedType);
                    Observe(candidates, assignment.Name, KindOf(assignedType));
                    break;
                case IfStatement branch:
                    ScanLocalKinds(branch.Then, candidates);
                    ScanLocalKinds(branch.Else, candidates);
                    break;
                case ForRangeStatement range:
                    _recordLocals.Observe(range.LocalName, SandboxType.I32);
                    Observe(candidates, range.LocalName, StackKind.I32);
                    ScanLocalKinds(range.Body, candidates);
                    break;
                case WhileStatement loop:
                    ScanLocalKinds(loop.Body, candidates);
                    break;
            }
        }
    }

    private static void Observe(Dictionary<string, StackKind> candidates, string name, StackKind kind)
    {
        if (!candidates.TryGetValue(name, out var existing))
        {
            candidates[name] = kind;
            return;
        }

        candidates[name] = existing == kind ? existing : StackKind.Boxed;
    }

    private static StackKind KindOf(SandboxType? type)
        => type switch
        {
            { Name: "I32" } => StackKind.I32,
            { Name: "I64" } => StackKind.I64,
            { Name: "F64" } => StackKind.F64,
            _ => StackKind.Boxed
        };

    private static SandboxType? TypeOf(StackKind kind)
        => kind switch
        {
            StackKind.I32 => SandboxType.I32,
            StackKind.I64 => SandboxType.I64,
            StackKind.F64 => SandboxType.F64,
            _ => null
        };

    private SandboxType? LocalSeedType(string name)
    {
        foreach (var parameter in _function.Parameters)
        {
            if (string.Equals(parameter.Name, name, StringComparison.Ordinal))
            {
                return parameter.Type;
            }
        }

        return null;
    }

    private SandboxType? InferCallType(CallExpression call, IReadOnlyDictionary<string, StackKind> localKinds)
        => call.Name switch
        {
            "record.get" => RecordLocalTypes.FieldType(call, argument => Infer(argument, localKinds)),
            "list.count" => SandboxType.I32,
            "numeric.toI64" => SandboxType.I64,
            "numeric.toF64" => SandboxType.F64,
            _ => _functionAnalysis.TryGetValue(call.Name, out var analysis)
                ? analysis.ReturnType
                : _bindings.TryGet(call.Name, out var binding) ? binding.ReturnType : null
        };
}
