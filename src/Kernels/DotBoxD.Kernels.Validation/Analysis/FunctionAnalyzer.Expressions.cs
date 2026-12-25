using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Sandbox;

namespace DotBoxD.Kernels.Validation;

internal sealed partial class FunctionAnalyzer
{
    private readonly HashSet<SandboxType> _checkedTypes = new(ReferenceEqualityComparer.Instance);

    private SandboxType AnalyzeExpression(
        Expression expression,
        FunctionScope scope,
        ref SandboxEffect effects,
        ref bool canReorder)
    {
        // Functions call functions and expressions nest: together a module can ask for far more frames than either
        // limit suggests. Running out of stack would end the host process, so it is reported as a validation error.
        ModuleWalk.Enter(_cancellationToken);
        effects |= SandboxEffect.Cpu;
        return expression switch
        {
            LiteralExpression literal => Sized(
                LiteralExpressionAnalyzer.Analyze(literal, ref effects, _declaredOpaqueIdTypes), literal.Span),
            VariableExpression variable => scope.Get(variable.Name, _diagnostics, variable.Span),
            UnaryExpression unary => AnalyzeUnary(unary, scope, ref effects, ref canReorder),
            BinaryExpression binary => AnalyzeBinary(binary, scope, ref effects, ref canReorder),
            CallExpression call => Bounded(AnalyzeCall(call, scope, ref effects, ref canReorder), call),
            _ => UnknownExpression(expression)
        };
    }

    // Declared types are checked for nesting depth where they are declared. A type inferred from a call
    // (list.of(list.of(…)) assigned to a fresh local, statement after statement) is checked here, or it could grow
    // one level per statement without limit, and every later comparison and message would walk all of it.
    private SandboxType Bounded(SandboxType type, CallExpression call)
    {
        if (_checkedTypes.Contains(type))
        {
            return type;
        }

        type = Sized(type, call.Span);
        if (!type.IsForbidden())
        {
            _checkedTypes.Add(type);
            return type;
        }

        _diagnostics.Add(new SandboxDiagnostic(
            "E-TYPE-UNKNOWN", $"call '{call.Name}' produces a forbidden type or one that is nested too deeply", Span: call.Span));
        return SandboxType.Unit;
    }

    // Every use of a value compares its whole type.
    private SandboxType Sized(SandboxType type, SourceSpan span)
    {
        if (!TypeSize.IsTooLarge(type))
        {
            return type;
        }

        _diagnostics.Add(TypeSize.TooLarge(span));
        return SandboxType.Unit;
    }

    private SandboxType UnknownExpression(Expression expression)
    {
        _diagnostics.Add(new SandboxDiagnostic("E-EXPR-UNKNOWN", $"unsupported expression '{expression.GetType().Name}'", Span: expression.Span));
        return SandboxType.Unit;
    }

    private SandboxType AnalyzeUnary(
        UnaryExpression unary,
        FunctionScope scope,
        ref SandboxEffect effects,
        ref bool canReorder)
    {
        var operand = AnalyzeExpression(unary.Operand, scope, ref effects, ref canReorder);
        if (unary.Operator == "!")
        {
            Require(operand, SandboxType.Bool, unary.Span);
            return SandboxType.Bool;
        }

        if (unary.Operator != "-")
        {
            _diagnostics.Add(new SandboxDiagnostic("E-OP-UNKNOWN", $"unknown unary operator '{unary.Operator}'", Span: unary.Span));
            return SandboxType.Unit;
        }

        return AnalyzeNumericUnary(unary, operand);
    }

    private SandboxType AnalyzeBinary(
        BinaryExpression binary,
        FunctionScope scope,
        ref SandboxEffect effects,
        ref bool canReorder)
    {
        var left = AnalyzeExpression(binary.Left, scope, ref effects, ref canReorder);
        var right = AnalyzeExpression(binary.Right, scope, ref effects, ref canReorder);
        if (TryAnalyzeEqualityBinary(binary, left, right, out var equality))
        {
            return equality;
        }

        if (TryAnalyzeComparisonBinary(binary, left, right, out var comparison))
        {
            return comparison;
        }

        if (TryAnalyzeBooleanBinary(binary, left, right, out var boolean))
        {
            return boolean;
        }

        if (binary.Operator is "+" or "-" or "*" or "/" or "%")
        {
            return AnalyzeNumericBinary(binary, left, right, comparison: false);
        }

        _diagnostics.Add(new SandboxDiagnostic("E-OP-UNKNOWN", $"unknown binary operator '{binary.Operator}'", Span: binary.Span));
        return SandboxType.Unit;
    }

    private bool TryAnalyzeEqualityBinary(
        BinaryExpression binary,
        SandboxType left,
        SandboxType right,
        out SandboxType type)
    {
        if (binary.Operator is "==" or "!=")
        {
            Require(left, right, binary.Span);
            type = SandboxType.Bool;
            return true;
        }

        type = SandboxType.Unit;
        return false;
    }

    private bool TryAnalyzeComparisonBinary(
        BinaryExpression binary,
        SandboxType left,
        SandboxType right,
        out SandboxType type)
    {
        if (binary.Operator is "<" or "<=" or ">" or ">=")
        {
            type = AnalyzeNumericBinary(binary, left, right, comparison: true);
            return true;
        }

        type = SandboxType.Unit;
        return false;
    }

    private bool TryAnalyzeBooleanBinary(
        BinaryExpression binary,
        SandboxType left,
        SandboxType right,
        out SandboxType type)
    {
        if (binary.Operator is "&&" or "||")
        {
            Require(left, SandboxType.Bool, binary.Span);
            Require(right, SandboxType.Bool, binary.Span);
            type = SandboxType.Bool;
            return true;
        }

        type = SandboxType.Unit;
        return false;
    }

    private SandboxType AnalyzeNumericUnary(UnaryExpression unary, SandboxType operand)
    {
        if (IsNumeric(operand))
        {
            return operand;
        }

        _diagnostics.Add(new SandboxDiagnostic(
            "E-TYPE-MISMATCH",
            $"expected numeric operand, got {operand.ToDisplayString()}",
            Span: unary.Span));
        return SandboxType.Unit;
    }

    private SandboxType AnalyzeNumericBinary(
        BinaryExpression binary,
        SandboxType left,
        SandboxType right,
        bool comparison)
    {
        if (left == right && IsNumeric(left))
        {
            return comparison ? SandboxType.Bool : left;
        }

        _diagnostics.Add(new SandboxDiagnostic(
            "E-TYPE-MISMATCH",
            $"expected matching numeric operands, got {left.ToDisplayString()} and {right.ToDisplayString()}",
            Span: binary.Span));
        return comparison ? SandboxType.Bool : SandboxType.Unit;
    }
}
