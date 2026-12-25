using DotBoxD.Plugins.Analyzer.Analysis.Rpc;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace DotBoxD.Plugins.Analyzer.Analysis.Lowering.Expressions;

/// <summary>
/// Collects the capabilities of <c>[Capability]</c> members below an event property. The host checks the same rule
/// on the verified IR (<c>PluginEventMemberReadCollector</c>): a member path needs the capabilities along it, and a
/// record, list or map used as a value needs every capability inside it. This side may declare more than the host
/// requires, never less.
/// </summary>
internal static class EventMemberCapabilities
{
    /// <summary>
    /// Adds the capabilities needed by the longest member path that starts with <paramref name="eventProperty"/>.
    /// </summary>
    public static void AddRead(
        MemberAccessExpressionSyntax eventProperty,
        SemanticModel model,
        ICollection<string> capabilities,
        CancellationToken cancellationToken)
    {
        ExpressionSyntax path = eventProperty;
        while (true)
        {
            if (path.Parent is ParenthesizedExpressionSyntax parenthesized)
            {
                path = parenthesized;
                continue;
            }

            if (path.Parent is not MemberAccessExpressionSyntax next || next.Expression != path)
            {
                break;
            }

            var symbol = model.GetSymbolInfo(next, cancellationToken).Symbol;
            if (symbol is IPropertySymbol property)
            {
                if (PluginSymbolReader.Capability(property, model.Compilation) is { } capability)
                {
                    capabilities.Add(capability);
                }
            }
            else if (symbol is not IFieldSymbol)
            {
                break;
            }

            path = next;
        }

        if (model.GetTypeInfo(path, cancellationToken).Type is { } type)
        {
            AddAll(type, model.Compilation, capabilities);
        }
    }

    /// <summary>Adds the capability of every gated member reachable from a value of <paramref name="type"/>.</summary>
    public static void AddAll(ITypeSymbol type, Compilation compilation, ICollection<string> capabilities)
        => AddAll(type, compilation, capabilities, new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default));

    private static void AddAll(
        ITypeSymbol type,
        Compilation compilation,
        ICollection<string> capabilities,
        HashSet<ITypeSymbol> visited)
    {
        // A polymorphic handle crosses as its scalar key, so its members never reach the kernel.
        if (!visited.Add(type) || PolymorphicHandleMetadataReader.TryResolve(type, compilation, out _))
        {
            return;
        }

        if (DotBoxDRpcTypeMapper.ListElementType(type) is { } element)
        {
            AddAll(element, compilation, capabilities, visited);
            return;
        }

        if (DotBoxDRpcTypeMapper.MapTypes(type) is { } map)
        {
            // Map keys are always scalars.
            AddAll(map.Value, compilation, capabilities, visited);
            return;
        }

        if (type is not INamedTypeSymbol named || !DotBoxDRpcTypeMapper.IsRecordDto(named))
        {
            return;
        }

        foreach (var member in DotBoxDRpcTypeMapper.RecordFields(named))
        {
            if (member.Symbol is IPropertySymbol property &&
                PluginSymbolReader.Capability(property, compilation) is { } capability)
            {
                capabilities.Add(capability);
            }

            AddAll(member.Type, compilation, capabilities, visited);
        }
    }
}
