using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace DotBoxD.UI.Razor;

internal sealed class UiRazorHandlerResolver
{
    private readonly Compilation _compilation;
    private readonly INamedTypeSymbol _component;

    public UiRazorHandlerResolver(Compilation compilation, INamedTypeSymbol component)
    {
        _compilation = compilation;
        _component = component;
    }

    public bool GeneratesKernel(string name)
        => ResolveAccessor(name) is not null || Resolve(name) is { } handler &&
            !handler.GetAttributes().Any(attribute =>
                attribute.AttributeClass?.ToDisplayString() == "DotBoxD.UI.Authoring.UiLocalHandlerAttribute" &&
                attribute.NamedArguments.Any(argument => argument.Key == "GenerateKernel" && argument.Value.Value is false));

    public ITypeSymbol? OutputType(string name)
        => ResolveAccessor(name)?.ReturnType is INamedTypeSymbol definition
            ? definition.TypeArguments[1] : Resolve(name)?.ReturnType;

    private IMethodSymbol? ResolveAccessor(string name)
        => Resolve(name + "UiKernel", accessor: true);

    public IMethodSymbol? Resolve(string method, bool accessor = false)
    {
        var handler = method.IndexOf('.') >= 0
            ? ResolveQualifiedHandler(method, accessor)
            : ResolveComponentHandler(method, accessor);
        return handler is not null && _compilation.IsSymbolAccessibleWithin(handler, _component)
            ? handler
            : null;
    }

    private IMethodSymbol? ResolveComponentHandler(string method, bool accessor)
    {
        for (var type = _component; type is not null; type = type.BaseType)
        {
            var handlers = type.GetMembers(method).OfType<IMethodSymbol>().Where(candidate => Matches(candidate, accessor)).ToArray();
            if (handlers.Length == 1)
            { return handlers[0]; }
        }
        return null;
    }

    private IMethodSymbol? ResolveQualifiedHandler(string method, bool accessor)
    {
        var source = _component.ContainingNamespace.IsGlobalNamespace
            ? "internal static class __UiRazorHandlerResolution { private const string Name = nameof(" + method + "); }"
            : "namespace " + _component.ContainingNamespace + " { internal static class __UiRazorHandlerResolution { private const string Name = nameof(" + method + "); } }";
        var parseOptions = (CSharpParseOptions)_component.DeclaringSyntaxReferences[0].SyntaxTree.Options;
        var tree = CSharpSyntaxTree.ParseText(source, parseOptions);
        var compilation = _compilation.AddSyntaxTrees(tree);
        var expression = tree.GetRoot().DescendantNodes().OfType<ArgumentSyntax>().Single().Expression;
        var model = compilation.GetSemanticModel(tree);
        var handler = MethodSymbol(model.GetSymbolInfo(expression));
        handler ??= expression is MemberAccessExpressionSyntax { Name: var name }
            ? MethodSymbol(model.GetSymbolInfo(name))
            : null;
        return handler is null ? null : OriginalHandler(handler, accessor);
    }

    private IMethodSymbol? OriginalHandler(IMethodSymbol handler, bool accessor)
    {
        var type = _compilation.GetTypeByMetadataName(MetadataName(handler.ContainingType));
        var handlers = type?.GetMembers(handler.Name).OfType<IMethodSymbol>().Where(candidate => Matches(candidate, accessor)).ToArray();
        return handlers is { Length: 1 } ? handlers[0] : null;
    }

    private static string MetadataName(INamedTypeSymbol type)
    {
        var name = type.MetadataName;
        for (var containing = type.ContainingType; containing is not null; containing = containing.ContainingType)
        { name = containing.MetadataName + "+" + name; }
        for (var ns = type.ContainingNamespace; !ns.IsGlobalNamespace; ns = ns.ContainingNamespace)
        { name = ns.MetadataName + "." + name; }
        return name;
    }

    private static IMethodSymbol? MethodSymbol(SymbolInfo info) => info.Symbol as IMethodSymbol ??
        (info.CandidateSymbols.Length == 1 ? info.CandidateSymbols[0] as IMethodSymbol : null);

    private bool Matches(IMethodSymbol candidate, bool accessor)
        => _compilation.IsSymbolAccessibleWithin(candidate, _component) &&
            (accessor ? IsAccessor(candidate) : IsLocalHandler(candidate));

    private bool IsAccessor(IMethodSymbol method)
        => method is { IsStatic: true, IsGenericMethod: false, Parameters.Length: 0 } &&
            method.ReturnType is INamedTypeSymbol result &&
            SymbolEqualityComparer.Default.Equals(result.OriginalDefinition,
                _compilation.GetTypeByMetadataName("DotBoxD.UI.Authoring.UiKernelDefinition`2"));

    private static bool IsLocalHandler(IMethodSymbol candidate) => candidate.IsStatic &&
        candidate.GetAttributes().Any(attribute => attribute.AttributeClass?.ToDisplayString() ==
            "DotBoxD.UI.Authoring.UiLocalHandlerAttribute");
}
