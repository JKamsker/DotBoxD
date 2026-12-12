using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace DotBoxD.UI.Razor;

internal sealed class UiRazorExpressions
{
    private readonly Compilation _compilation;
    private readonly INamedTypeSymbol _component;
    private readonly UiRazorHandlerResolver _handlers;
    private readonly IReadOnlyList<string> _endpointConstants;
    private readonly Dictionary<string, string> _values = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ITypeSymbol> _kernelOutputTypes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ITypeSymbol> _stateTypes = new(StringComparer.Ordinal);
    private readonly HashSet<string> _states = new(StringComparer.Ordinal);
    private readonly HashSet<string> _resources = new(StringComparer.Ordinal);

    public UiRazorExpressions(Compilation compilation, INamedTypeSymbol component, IReadOnlyList<string> endpointConstants)
    {
        _compilation = compilation;
        _component = component;
        _handlers = new UiRazorHandlerResolver(compilation, component);
        _endpointConstants = endpointConstants;
    }

    public string State(string declaration)
    {
        var syntax = SyntaxFactory.ParseStatement(declaration) as LocalDeclarationStatementSyntax;
        if (syntax is null || syntax.ContainsDiagnostics || syntax.Declaration.Variables.Count != 1)
        { throw new NotSupportedException("Use @state int|bool|double|string|items name = literal;"); }
        var type = syntax.Declaration.Type.ToString();
        var variable = syntax.Declaration.Variables[0];
        var initial = variable.Initializer?.Value;
        var kind = StateType(type);
        var value = StateValue(type, initial);
        var name = Identifier(variable.Identifier.ValueText);
        Add(name, kind);
        _stateTypes.Add(name, StateSymbol(type));
        _states.Add(name);
        return "var " + name + " = builder.State(" + value + ");";
    }

    private static string StateType(string type) => type switch
    {
        "int" => "int",
        "bool" => "bool",
        "double" => "double",
        "string" => "string",
        "items" => "global::System.Collections.Immutable.ImmutableArray<global::DotBoxD.UI.UiListItem>",
        _ => throw new NotSupportedException("State uses int, bool, double, string or items; arbitrary CLR state cannot cross the UI boundary.")
    };

    private static string StateValue(string type, ExpressionSyntax? initial) =>
        type == "items" && initial is CollectionExpressionSyntax { Elements.Count: 0 }
            ? "global::System.Collections.Immutable.ImmutableArray<global::DotBoxD.UI.UiListItem>.Empty"
            : Literal(initial?.ToString() ?? "", type);

    public string Kernel(string declaration)
    {
        var parts = Assignment(declaration);
        var call = Call(parts.Value, "Bind");
        if (call.Count is < 1 or > 2)
        { throw new NotSupportedException("Use @kernel name = Ui.Bind(LocalMethod[, state]); with a [UiLocalHandler] method."); }
        var method = QualifiedName(call[0]);
        if (!GeneratesLocalKernel(call[0]))
        { throw new NotSupportedException("Local kernel handler '" + call[0] + "' must be an accessible [UiLocalHandler] method that generates a kernel."); }
        if (call.Count == 2 && !_states.Contains(call[1]))
        { throw new NotSupportedException("Kernel inputs must name a declared typed state slot."); }
        Add(parts.Name, "kernel");
        _kernelOutputTypes.Add(parts.Name, LocalHandlerOutput(method));
        return "var " + parts.Name + " = builder.Kernel(" + method + "UiKernel()" +
            (call.Count == 2 ? ", " + call[1] : "") + ");";
    }

    private bool GeneratesLocalKernel(string name)
    {
        var parts = name.Split('.');
        if (parts.Length > 2 || parts.Length == 2 && parts[0] != _component.Name)
        { return false; }
        var handlerName = parts[parts.Length - 1];
        for (var type = _component; type is not null; type = type.BaseType)
        {
            if (type.GetMembers(handlerName).OfType<IMethodSymbol>().Any(method =>
                _compilation.IsSymbolAccessibleWithin(method, _component) &&
                method.GetAttributes().Any(attribute =>
                    attribute.AttributeClass?.ToDisplayString() == "DotBoxD.UI.Authoring.UiLocalHandlerAttribute" &&
                    !attribute.NamedArguments.Any(argument => argument.Key == "GenerateKernel" && argument.Value.Value is false))))
            { return true; }
        }
        return false;
    }

    public string Resource(string declaration)
    {
        var parts = Assignment(declaration);
        var literal = SyntaxFactory.ParseExpression(parts.Value) as LiteralExpressionSyntax;
        if (literal?.Token.Value is not string handle || literal.ContainsDiagnostics || !ValidResourceHandle(handle))
        { throw new NotSupportedException("Resource handles must be opaque host-granted identifiers; URLs and filesystem paths are forbidden."); }
        Add(parts.Name, "resource");
        _resources.Add(parts.Name);
        return "var " + parts.Name + " = builder.Resource(" + SymbolDisplay.FormatLiteral(handle, quote: true) + ");";
    }

    public string Property(string text, string type)
    {
        if (IsEscapedText(text, type))
        { return "global::DotBoxD.UI.Authoring.UiLiteral.Text(" + SymbolDisplay.FormatLiteral(text.Substring(1), quote: true) + ")"; }
        if (!text.StartsWith("@", StringComparison.Ordinal))
        { return "global::DotBoxD.UI.Authoring.UiLiteral." + LiteralFactory(type) + "(" + AttributeLiteral(text, type) + ")"; }
        var expression = text.Substring(1);
        var input = expression.StartsWith("Ui.TwoWay(", StringComparison.Ordinal);
        var arguments = Call(expression, input ? "TwoWay" : "Bind");
        if (arguments.Count != 1 || !_values.ContainsKey(arguments[0]) || _resources.Contains(arguments[0]))
        { throw new NotSupportedException("Bindings name one declared state or kernel: @Ui.Bind(name) or @Ui.TwoWay(state)."); }
        var name = arguments[0];
        if (input && !_states.Contains(name))
        { throw new NotSupportedException("Two-way inputs require a typed state slot, not a kernel."); }
        ValidateBindingType(name, type);
        return input ? "global::DotBoxD.UI.Authoring.UiBinding<" + type + ">.Input(" + name + ")"
            : "((global::DotBoxD.UI.Authoring.UiBinding<" + type + ">)" + name + ")";
    }

    private void ValidateBindingType(string name, string propertyType)
    {
        var valueType = _values[name];
        if (valueType != "kernel" && valueType != propertyType)
        { throw new NotSupportedException("Binding '" + name + "' has type '" + valueType + "', but this property requires '" + propertyType + "'."); }
    }

    public string Image(string text)
    {
        var name = text.TrimStart('@');
        if (!_resources.Contains(name))
        { throw new NotSupportedException("Image Resource must name an @resource declaration; URLs and filesystem paths are forbidden."); }
        return "global::DotBoxD.UI.Authoring.UiLiteral.Integer(" + name + ")";
    }

    public string Event(string element, string text)
    {
        if (!text.StartsWith("@Ui.", StringComparison.Ordinal))
        { throw new NotSupportedException("OnClick requires @Ui.Handle(kernel, state) or @Ui.Remote(endpoint)."); }
        if (text.StartsWith("@Ui.Remote(", StringComparison.Ordinal))
        {
            var call = Call(text.Substring(1), "Remote");
            if (call.Count != 1)
            { throw new NotSupportedException("Remote routes require one positive endpoint ID or generated endpoint constant."); }
            var endpoint = int.TryParse(call[0], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var id) && id > 0
                ? call[0]
                : EndpointConstant(call[0]);
            return "builder.Remote(" + element + ", " + endpoint + ")";
        }
        var local = Call(text.Substring(1), "Handle");
        if (local.Count != 2 || !_values.TryGetValue(local[0], out var type) || type != "kernel" || !_states.Contains(local[1]))
        { throw new NotSupportedException("Local events use @Ui.Handle(declaredKernel, outputState); lower methods with [UiLocalHandler]."); }
        if (_kernelOutputTypes.TryGetValue(local[0], out var output) && _stateTypes.TryGetValue(local[1], out var state) &&
            !SymbolEqualityComparer.Default.Equals(output, state))
        { throw new NotSupportedException("Local event output state must match the declared local handler return type."); }
        return "builder.Handle(" + element + ", " + local[0] + ", " + local[1] + ")";
    }

    private ITypeSymbol LocalHandlerOutput(string method)
    {
        if (_handlers.Resolve(method) is not { } handler)
        { throw new NotSupportedException("Kernels must name an accessible static [UiLocalHandler] method."); }
        return handler.ReturnType;
    }

    private ITypeSymbol StateSymbol(string type) => type switch
    {
        "int" => _compilation.GetSpecialType(SpecialType.System_Int32),
        "bool" => _compilation.GetSpecialType(SpecialType.System_Boolean),
        "double" => _compilation.GetSpecialType(SpecialType.System_Double),
        "string" => _compilation.GetSpecialType(SpecialType.System_String),
        "items" => ItemsType(),
        _ => throw new NotSupportedException("State uses int, bool, double, string or items; arbitrary CLR state cannot cross the UI boundary.")
    };

    private ITypeSymbol ItemsType()
    {
        var items = _compilation.GetTypeByMetadataName("DotBoxD.UI.UiListItem");
        var array = _compilation.GetTypeByMetadataName("System.Collections.Immutable.ImmutableArray`1");
        return items is not null && array is not null ? array.Construct(items) : _compilation.GetSpecialType(SpecialType.System_Object);
    }

    public string Composition(string name, string arguments, INamedTypeSymbol component)
    {
        var values = arguments.Length == 0 ? Array.Empty<string>() : arguments.Split(',').Select(v => v.Trim()).ToArray();
        if (values.Any(v => !_values.ContainsKey(v)))
        { throw new NotSupportedException("Composition arguments must name declared state, kernel or resource handles."); }
        var (type, resolution) = ResolveCompositionType(name, component);
        if (type is null)
        { throw new NotSupportedException("Unknown composition type '" + name + "'. Use a concrete IUiComponent worker-side composition."); }
        if (IsSameSourceType(type, component))
        { throw new NotSupportedException("Composition type '" + name + "' cannot compose its own component; recursive compositions never terminate."); }
        if (!IsConcreteUiComponent(type, resolution))
        { throw new NotSupportedException("Composition type '" + name + "' must be a concrete IUiComponent worker-side composition."); }
        return "((global::DotBoxD.UI.Authoring.IUiComponent)new " + QualifiedName(type) + "(" + string.Join(", ", values) + ")).Render(builder)";
    }

    private (INamedTypeSymbol? Type, Compilation Resolution) ResolveCompositionType(string name, INamedTypeSymbol component)
    {
        var typeName = QualifiedName(name);
        var resolved = ResolveConstructionType(typeName, component);
        return resolved.Type is null ? ResolveConstructionType("global::" + typeName, component) : resolved;
    }

    // The resolved symbol belongs to the probe compilation, so every later semantic check must use that
    // compilation rather than the generator's original one.
    private (INamedTypeSymbol? Type, Compilation Resolution) ResolveConstructionType(string typeName, INamedTypeSymbol component)
    {
        var source = component.ContainingNamespace.IsGlobalNamespace
            ? "internal sealed class __UiRazorCompositionResolution { private object Value = new " + typeName + "(); }"
            : "namespace " + component.ContainingNamespace + " { internal sealed class __UiRazorCompositionResolution { private object Value = new " + typeName + "(); } }";
        var parseOptions = (CSharpParseOptions)component.DeclaringSyntaxReferences[0].SyntaxTree.Options;
        var tree = CSharpSyntaxTree.ParseText(source, parseOptions);
        var compilation = _compilation.AddSyntaxTrees(tree);
        var creation = tree.GetRoot().DescendantNodes().OfType<ObjectCreationExpressionSyntax>().Single();
        return (compilation.GetSemanticModel(tree).GetTypeInfo(creation).Type as INamedTypeSymbol, compilation);
    }

    private static bool IsSameSourceType(INamedTypeSymbol type, INamedTypeSymbol component)
        => string.Equals(QualifiedName(type), QualifiedName(component), StringComparison.Ordinal) &&
            string.Equals(type.ContainingAssembly?.Name, component.ContainingAssembly?.Name, StringComparison.Ordinal);

    private static bool IsConcreteUiComponent(INamedTypeSymbol type, Compilation resolution)
    {
        var componentInterface = resolution.GetTypeByMetadataName("DotBoxD.UI.Authoring.IUiComponent");
        var implementsInterface = componentInterface is not null && type.AllInterfaces.Any(@interface =>
            SymbolEqualityComparer.Default.Equals(@interface, componentInterface));
        var generatedComponent = UiRazorGenerator.GeneratesComponentImplementation(type, resolution);
        var constructible = type.TypeKind == TypeKind.Struct || type.TypeKind == TypeKind.Class && !type.IsAbstract;
        return !type.IsRefLikeType && constructible && (implementsInterface || generatedComponent);
    }

    private void Add(string name, string type)
    {
        if (name == "builder" || _values.ContainsKey(name))
        { throw new NotSupportedException("State, kernel and resource names must be unique and cannot be 'builder'."); }
        _values.Add(name, type);
    }

    private static (string Name, string Value) Assignment(string declaration)
    {
        var equal = declaration.IndexOf('=');
        if (equal <= 0 || !declaration.EndsWith(";", StringComparison.Ordinal))
        { throw new NotSupportedException("Declarations use name = value; on a separate line."); }
        return (Identifier(declaration.Substring(0, equal).Trim()), declaration.Substring(equal + 1).Trim().TrimEnd(';').Trim());
    }

    private static string Identifier(string name) => SyntaxFacts.IsValidIdentifier(name) && SyntaxFacts.GetKeywordKind(name) == SyntaxKind.None
        ? name : throw new NotSupportedException("Use ordinary C# identifiers for declared UI values.");

    private static bool ValidResourceHandle(string handle) => handle.Length is > 0 and <= 128 && handle.All(IsResourceHandleCharacter);

    private static bool IsResourceHandleCharacter(char character) => character is >= 'a' and <= 'z' or
        >= 'A' and <= 'Z' or >= '0' and <= '9' or '.' or '_' or '-';

    private static string QualifiedName(string name)
        => string.Join(".", name.Split('.').Select(Identifier));

    private static string QualifiedName(INamedTypeSymbol type)
        => type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

    private string EndpointConstant(string name)
    {
        var endpoint = QualifiedName(name);
        if (!_endpointConstants.Contains(endpoint, StringComparer.Ordinal))
        { throw new NotSupportedException("Remote routes require one positive endpoint ID or an available generated endpoint constant."); }
        return endpoint;
    }

    private static IReadOnlyList<string> Call(string text, string method)
    {
        var syntax = SyntaxFactory.ParseExpression(text) as InvocationExpressionSyntax;
        if (syntax is null || syntax.ContainsDiagnostics || syntax.Expression.ToString() != "Ui." + method ||
            syntax.ArgumentList.Arguments.Any(a => a.NameColon is not null || !a.RefKindKeyword.IsKind(SyntaxKind.None)))
        { throw new NotSupportedException("Use the closed Ui.Bind/TwoWay/Handle/Remote syntax; arbitrary expressions, delegates and services are forbidden."); }
        return syntax.ArgumentList.Arguments.Select(a => a.Expression.ToString()).ToArray();
    }

    private static string Literal(string text, string type)
    {
        var syntax = SyntaxFactory.ParseExpression(text);
        if (syntax is PrefixUnaryExpressionSyntax && type is not "int" and not "double")
        { throw new NotSupportedException("Only numeric literals can be negated; boolean and string state use typed literals."); }
        var value = syntax is PrefixUnaryExpressionSyntax prefix && prefix.IsKind(SyntaxKind.UnaryMinusExpression)
            ? prefix.Operand : syntax;
        if (syntax.ContainsDiagnostics || value is not LiteralExpressionSyntax literal || !Matches(literal, syntax, type))
        { throw new NotSupportedException("Initial state and literal properties require finite typed literals; use a restricted kernel for computed values."); }
        return type == "double" ? "(double)(" + text + ")" : text;
    }

    private static bool IsMinimumInt32(ExpressionSyntax syntax, LiteralExpressionSyntax literal)
        => syntax.IsKind(SyntaxKind.UnaryMinusExpression) &&
            literal.Token.Value is uint && literal.Token.Text.Replace("_", "") == "2147483648";

    private static bool Matches(LiteralExpressionSyntax literal, ExpressionSyntax syntax, string type) => type switch
    {
        "string" => literal.IsKind(SyntaxKind.StringLiteralExpression),
        "bool" => literal.IsKind(SyntaxKind.TrueLiteralExpression) || literal.IsKind(SyntaxKind.FalseLiteralExpression),
        "int" => literal.Token.Value is int || IsMinimumInt32(syntax, literal),
        "double" => literal.Token.Value is int or double,
        _ => false
    };

    private static bool IsEscapedText(string text, string type)
        => type == "string" && text.StartsWith("@@", StringComparison.Ordinal);

    private static string AttributeLiteral(string text, string type)
        => type == "string" ? SymbolDisplay.FormatLiteral(text, quote: true) : Literal(text, type);

    private static string LiteralFactory(string type) => type switch
    { "string" => "Text", "int" => "Integer", "bool" => "Boolean", "double" => "Number", _ => throw new NotSupportedException("Items require a typed state binding.") };
}
