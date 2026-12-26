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
        if (model.GetTypeInfo(eventProperty, cancellationToken).Type is { } propertyType &&
            IsHandle(propertyType, model.Compilation))
        {
            return;
        }

        ExpressionSyntax path = eventProperty;
        while (NextStep(path, model, cancellationToken) is { } next)
        {
            if (next.Symbol is IPropertySymbol property &&
                PluginSymbolReader.Capability(property, model.Compilation) is { } capability)
            {
                capabilities.Add(capability);
            }

            path = next.Access;
        }

        if (model.GetTypeInfo(path, cancellationToken).Type is { } type)
        {
            AddAll(type, model.Compilation, capabilities);
        }
    }

    // The property or field read directly off "path", if any.
    private static (MemberAccessExpressionSyntax Access, ISymbol Symbol)? NextStep(
        ExpressionSyntax path,
        SemanticModel model,
        CancellationToken cancellationToken)
    {
        while (path.Parent is ParenthesizedExpressionSyntax parenthesized)
        {
            path = parenthesized;
        }

        return path.Parent is MemberAccessExpressionSyntax access &&
               access.Expression == path &&
               model.GetSymbolInfo(access, cancellationToken).Symbol is { } symbol and (IPropertySymbol or IFieldSymbol)
            ? (access, symbol)
            : null;
    }

    /// <summary>Adds every capability an event carries, for a chain that uses the event as a value.</summary>
    public static void AddWholeEvent(
        INamedTypeSymbol eventType,
        Compilation compilation,
        ICollection<string> capabilities)
    {
        foreach (var property in PluginEventPropertyReader.Read(eventType))
        {
            AddWholeProperty(property, compilation, capabilities);
        }
    }

    /// <summary>
    /// Adds the capabilities of an event property named by a lambda parameter that has no type yet, because the
    /// hook registry it comes from is generated in the same compilation. Only <c>e.Property</c> lowers there.
    /// </summary>
    public static void AddUnboundRead(
        ITypeSymbol? eventType,
        string propertyName,
        Compilation compilation,
        ICollection<string> capabilities)
    {
        if (eventType is not INamedTypeSymbol named)
        {
            return;
        }

        foreach (var property in PluginEventPropertyReader.Read(named))
        {
            if (string.Equals(property.Name, propertyName, StringComparison.Ordinal))
            {
                AddWholeProperty(property, compilation, capabilities);
            }
        }
    }

    private static void AddWholeProperty(
        IPropertySymbol property,
        Compilation compilation,
        ICollection<string> capabilities)
    {
        if (PluginSymbolReader.Capability(property, compilation) is { } capability)
        {
            capabilities.Add(capability);
        }

        if (!IsHandle(property.Type, compilation))
        {
            AddAll(property.Type, compilation, capabilities);
        }
    }

    // An event property that is a polymorphic handle crosses as its scalar key, so its members never reach the
    // kernel. A handle inside a record, list or map marshals like any other record.
    private static bool IsHandle(ITypeSymbol type, Compilation compilation)
        => PolymorphicHandleMetadataReader.TryResolve(type, compilation, out _);

    /// <summary>Adds the capability of every gated member reachable from a value of <paramref name="type"/>.</summary>
    private static void AddAll(ITypeSymbol type, Compilation compilation, ICollection<string> capabilities)
    {
        // A type that cannot cross never reaches the kernel, and may nest ever larger versions of itself.
        if (SandboxTypeSourceEmitter.TryEmit(type) is not null)
        {
            AddAll(type, compilation, capabilities, new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default));
        }
    }

    private static void AddAll(
        ITypeSymbol type,
        Compilation compilation,
        ICollection<string> capabilities,
        HashSet<ITypeSymbol> visited)
    {
        if (!visited.Add(type))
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
