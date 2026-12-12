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
        => Resolve(name) is { } handler &&
            !handler.GetAttributes().Any(attribute =>
                attribute.AttributeClass?.ToDisplayString() == "DotBoxD.UI.Authoring.UiLocalHandlerAttribute" &&
                attribute.NamedArguments.Any(argument => argument.Key == "GenerateKernel" && argument.Value.Value is false));

    public IMethodSymbol? Resolve(string method)
    {
        var handler = method.IndexOf('.') >= 0
            ? ResolveQualifiedHandler(method)
            : ResolveComponentHandler(method);
        return handler is not null && _compilation.IsSymbolAccessibleWithin(handler, _component)
            ? handler
            : null;
    }

    private IMethodSymbol? ResolveComponentHandler(string method)
    {
        for (var type = _component; type is not null; type = type.BaseType)
        {
            var handlers = type.GetMembers(method).OfType<IMethodSymbol>().Where(IsLocalHandler).ToArray();
            if (handlers.Length == 1)
            { return handlers[0]; }
        }
        return null;
    }

    private IMethodSymbol? ResolveQualifiedHandler(string method)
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
        return handler is null ? null : OriginalHandler(handler);
    }

    private IMethodSymbol? OriginalHandler(IMethodSymbol handler)
    {
        var type = _compilation.GetTypeByMetadataName(MetadataName(handler.ContainingType));
        var handlers = type?.GetMembers(handler.Name).OfType<IMethodSymbol>().Where(IsLocalHandler).ToArray();
        return handlers is { Length: 1 } ? handlers[0] : null;
    }

    private static string MetadataName(INamedTypeSymbol type)
    {
        var name = type.MetadataName;
        for (var ns = type.ContainingNamespace; !ns.IsGlobalNamespace; ns = ns.ContainingNamespace)
        { name = ns.MetadataName + "." + name; }
        return name;
    }

    private static IMethodSymbol? MethodSymbol(SymbolInfo info) => info.Symbol as IMethodSymbol ??
        (info.CandidateSymbols.Length == 1 ? info.CandidateSymbols[0] as IMethodSymbol : null);

    private static bool IsLocalHandler(IMethodSymbol candidate) => candidate.IsStatic &&
        candidate.GetAttributes().Any(attribute => attribute.AttributeClass?.ToDisplayString() ==
            "DotBoxD.UI.Authoring.UiLocalHandlerAttribute");
}
