using DotBoxD.Plugins.Analyzer.Analysis.Lowering;
using DotBoxD.Plugins.Analyzer.Analysis.Lowering.Expressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
namespace DotBoxD.Plugins.Analyzer.Analysis.Rpc;
/// <summary>
/// Expression lowering and JSON emission for <see cref="DotBoxDRpcJsonLowerer"/>.
/// </summary>
internal sealed partial class DotBoxDRpcJsonLowerer
{
    public string LowerExpression(ExpressionSyntax expression)
    {
        _cancellationToken.ThrowIfCancellationRequested();
        if (_expressionOverride?.Invoke(expression) is { } overridden)
        {
            return ApplyNumericConversion(expression, overridden);
        }

        if (TryLowerConstantExpression(expression, out var constant))
        {
            return ApplyNumericConversion(expression, constant);
        }

        // The compiler reports a conversion of (x) for x as well, so x is converted already.
        if (expression is ParenthesizedExpressionSyntax parenthesized)
        {
            return LowerExpression(parenthesized.Expression);
        }

        var lowered = TryLowerSimpleExpression(expression) ??
                      TryLowerStructuredExpression(expression) ??
                      throw new NotSupportedException($"Server extension expression '{expression}' is not supported.");
        return ApplyNumericConversion(expression, lowered);
    }

    private bool TryLowerConstantExpression(ExpressionSyntax expression, out string lowered)
    {
        lowered = string.Empty;
        if (ModelFor(expression).GetConstantValue(expression, _cancellationToken) is not { HasValue: true } constant)
        {
            return false;
        }

        if (constant.Value is string)
        {
            Allocates = true;
        }

        lowered = LiteralJson(expression, constant.Value);
        return true;
    }

    private string? TryLowerSimpleExpression(ExpressionSyntax expression)
        => expression switch
        {
            AwaitExpressionSyntax awaited => LowerExpression(awaited.Expression),
            IdentifierNameSyntax identifier => LowerIdentifier(identifier),
            PrefixUnaryExpressionSyntax unary => LowerUnary(unary),
            CastExpressionSyntax cast => LowerCast(cast),
            _ => null
        };

    private string? TryLowerStructuredExpression(ExpressionSyntax expression)
        => expression switch
        {
            BinaryExpressionSyntax binary => LowerBinary(binary),
            InvocationExpressionSyntax invocation => LowerInvocation(invocation),
            ObjectCreationExpressionSyntax creation => LowerRecordCreation(creation),
            ImplicitObjectCreationExpressionSyntax creation => LowerRecordCreation(creation),
            ElementAccessExpressionSyntax element => LowerElementAccess(element),
            MemberAccessExpressionSyntax member => LowerMemberAccess(member),
            _ => null
        };

    private string LowerUnary(PrefixUnaryExpressionSyntax unary)
    {
        RpcOperatorSemanticsValidator.ValidateUnary(unary, ModelFor(unary), _cancellationToken);
        return unary.Kind() switch
        {
            SyntaxKind.LogicalNotExpression => Obj(("unary", Str("not")), ("operand", LowerExpression(unary.Operand))),
            SyntaxKind.UnaryMinusExpression => Obj(("unary", Str("-")), ("operand", LowerExpression(unary.Operand))),
            SyntaxKind.UnaryPlusExpression => LowerExpression(unary.Operand),
            _ => throw new NotSupportedException($"Server extension unary '{unary.Kind()}' is not supported.")
        };
    }

    private string LowerBinary(BinaryExpressionSyntax binary)
        => LowerBinary(binary, LowerExpression);

    private string LowerBinary(BinaryExpressionSyntax binary, Func<ExpressionSyntax, string> lower)
    {
        ValidateBinarySingleSemantics(binary);
        RpcOperatorSemanticsValidator.Validate(binary, ModelFor(binary), _cancellationToken);

        if (binary.Kind() == SyntaxKind.AddExpression)
        {
            var leftIsString = IsStringExpression(binary.Left);
            var rightIsString = IsStringExpression(binary.Right);
            if (leftIsString && rightIsString)
            {
                Allocates = true;
                return LowerBinaryOperands(binary, lower, concatenate: true);
            }

            if (leftIsString || rightIsString)
            {
                throw new NotSupportedException(
                    "Server extension operator '+' requires both operands to be strings or matching numeric operands.");
            }
        }

        return LowerBinaryOperands(binary, lower);
    }

    private string LiteralJson(ExpressionSyntax expression, object? value)
    {
        var converted = ModelFor(expression).GetTypeInfo(expression, _cancellationToken).ConvertedType;
        if (converted is INamedTypeSymbol { TypeKind: TypeKind.Enum } enumType)
        {
            return EnumLiteralJson(enumType, value);
        }

        if (value is decimal decimalValue)
        {
            return DecimalLiteralJson(decimalValue);
        }
        return LiteralJson(value);
    }
    private string LowerInvocation(InvocationExpressionSyntax invocation)
    {
        var symbolInfo = _model.GetSymbolInfo(invocation, _cancellationToken);
        if (symbolInfo.Symbol is IMethodSymbol calledMethod)
        { _validateInvocation?.Invoke(calledMethod); }
        if (TryLowerInvariantInt32Text(invocation) is { } text)
        { return text; }
        if (TryLowerServiceHandleInvocation(invocation) is { } serviceHandleCall)
        {
            return serviceHandleCall;
        }
        if (TryLowerMapMethod(invocation) is { } mapCall)
        {
            return mapCall;
        }

        if (symbolInfo.Symbol is IMethodSymbol method &&
            DotBoxDHostBindingExpressionLowerer.HostBinding(method, _model.Compilation) is { } binding)
        {
            AddBindingMetadata(binding);
            var args = LowerArgumentsInParameterOrder(
                invocation.ArgumentList.Arguments,
                method.Parameters,
                $"Host binding '{binding.BindingId}'");
            return Call(binding.BindingId, null, args);
        }
        if (TryLowerServerContextHostBinding(invocation, symbolInfo.Symbol as IMethodSymbol) is { } serverContextCall)
        {
            return serverContextCall;
        }
        if (TryLowerKernelMethodInvocation(invocation) is { } kernelMethod)
        {
            return kernelMethod;
        }

        throw new NotSupportedException($"Server extension call '{invocation}' is not a host binding.");
    }

    private string? TryLowerServerContextHostBinding(
        InvocationExpressionSyntax invocation,
        IMethodSymbol? resolvedMethod)
    {
        if (_serverContextHostBindings.Resolve(invocation, resolvedMethod) is not { } resolved)
        {
            return null;
        }

        AddBindingMetadata(resolved.Binding);
        var args = LowerArgumentsInParameterOrder(
            invocation.ArgumentList.Arguments,
            resolved.Method.Parameters,
            $"Host binding '{resolved.Binding.BindingId}'");
        return Call(resolved.Binding.BindingId, null, args);
    }
    private string LowerMemberAccess(MemberAccessExpressionSyntax member)
    {
        if (TryLowerLiveSettingMemberAccess(member) is { } liveSetting)
        {
            return liveSetting;
        }

        var receiverType = TypeOf(member.Expression);
        if (string.Equals(member.Name.Identifier.ValueText, "Count", StringComparison.Ordinal) &&
            DotBoxDRpcTypeMapper.ListElementType(receiverType) is not null)
        {
            return Call("list.count", null, LowerExpression(member.Expression));
        }
        if (DotBoxDRpcTypeMapper.ListElementType(receiverType) is not null)
        {
            throw new NotSupportedException($"Server extension list member access '{member}' is not supported.");
        }
        if (receiverType is INamedTypeSymbol named && DotBoxDRpcTypeMapper.IsRecordDto(named))
        {
            var fields = DotBoxDRpcTypeMapper.RecordFields(named);
            for (var i = 0; i < fields.Count; i++)
            {
                if (string.Equals(fields[i].Name, member.Name.Identifier.ValueText, StringComparison.Ordinal))
                {
                    return Call("record.get", null, LowerExpression(member.Expression), I32(i));
                }
            }
        }
        throw new NotSupportedException($"Server extension member access '{member}' is not supported.");
    }
    private string LowerElementAccess(ElementAccessExpressionSyntax element)
    {
        var receiverType = TypeOf(element.Expression);
        if (element.ArgumentList.Arguments.Count == 1 &&
            DotBoxDRpcTypeMapper.ListElementType(receiverType) is not null)
        {
            return LowerReceiverCall("list.get", element.Expression,
                element.ArgumentList.Arguments[0].Expression,
                _model.Compilation.GetSpecialType(SpecialType.System_Int32), "Server extension list index");
        }
        return TryLowerMapElementGet(element, receiverType)
            ?? throw new NotSupportedException($"Server extension indexing '{element}' is not supported.");
    }
    internal ITypeSymbol TypeOf(ExpressionSyntax expression)
    {
        if (FallbackLocalType(expression) is { } fallbackLocalType)
        {
            return fallbackLocalType;
        }

        if (_serverContextHostBindings.TryGetContextType(expression) is { } serverContextType)
        {
            return serverContextType;
        }

        var type = ModelFor(expression).GetTypeInfo(expression, _cancellationToken);
        return type.Type
               ?? type.ConvertedType
               ?? throw new NotSupportedException($"Server extension could not resolve the type of '{expression}'.");
    }

    internal bool IsStringExpression(ExpressionSyntax expression)
        => TypeOf(expression).SpecialType == SpecialType.System_String;

    private string? TryLowerDerivedListCount(
        ExpressionSyntax expression,
        IReadOnlyDictionary<ISymbol, string> memberBindings,
        INamedTypeSymbol named,
        RecordMember derived)
    {
        if (expression is not MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Count" } count ||
            DotBoxDRpcTypeMapper.ListElementType(TypeOf(count.Expression)) is null)
        {
            return null;
        }

        return Call("list.count", null, LowerDerivedExpression(count.Expression, memberBindings, named, derived));
    }

    private string? LowerDerivedMemberAccess(
        MemberAccessExpressionSyntax member,
        IReadOnlyDictionary<ISymbol, string> memberBindings,
        INamedTypeSymbol named,
        RecordMember derived)
    {
        if (TypeOf(member.Expression) is not INamedTypeSymbol receiver ||
            !DotBoxDRpcTypeMapper.IsRecordDto(receiver))
        {
            return null;
        }

        var fields = DotBoxDRpcTypeMapper.RecordFields(receiver);
        for (var i = 0; i < fields.Count; i++)
        {
            if (string.Equals(fields[i].Name, member.Name.Identifier.ValueText, StringComparison.Ordinal))
            {
                return RecordGet(LowerDerivedExpression(member.Expression, memberBindings, named, derived), i);
            }
        }

        return null;
    }

    internal static bool HasRpcServiceAttribute(ITypeSymbol type)
    {
        foreach (var attribute in type.GetAttributes())
        {
            if (DotBoxDMetadataNames.IsRpcServiceAttribute(attribute.AttributeClass?.ToDisplayString()))
            {
                return true;
            }
        }

        return false;
    }

}
